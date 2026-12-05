using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Security.Cryptography;

namespace ZapretManager {
public class Sample { public string Target,Error="";public bool Core,Success,Unknown;public int Http;public double Seconds; }
public class Measurement {public List<Sample> Samples=new List<Sample>();public int Good {get{return Samples.Count(s=>s.Success);}}public int Media {get{return Samples.Count(s=>s.Target.StartsWith("Discord media")&&s.Success);}}public bool Valid {get{return Samples.Any(s=>s.Core)&&Samples.Where(s=>s.Core).GroupBy(s=>s.Target).All(g=>g.Count(s=>s.Success)>g.Count()/2)&&!Samples.Any(s=>s.Target.StartsWith("Discord media")&&!s.Success&&!s.Unknown);}}public double Median {get{return Quantile(.5);}}public double P90 {get{return Quantile(.9);}} double Quantile(double f){var t=Samples.Where(s=>s.Success&&s.Seconds>0).Select(s=>s.Seconds).OrderBy(x=>x).ToArray();return t.Length==0?6:t[(int)Math.Floor((t.Length-1)*f)];}}
public class Candidate {public string Id,Name,Error;public string[] Lua;public Measurement Measurement;}
public static class Network {
 internal const int QuickUdpTimeoutMs=1500;
 static string Curl {get{return Path.Combine(Environment.SystemDirectory,"curl.exe");}}
 internal static string HttpArguments(string proxy,string body,string url){return CurlCommand.Route(proxy)+" --http1.1 --tlsv1.2 -sS -L --connect-timeout 3 --max-time 6 -H \"Cache-Control: no-cache\" -o "+Core.Quote(body)+" -w \"%{http_code} %{time_total}\" "+Core.Quote(url);}
 internal static string QuicArguments(){return CurlCommand.Route(null)+" --http3-only --connect-timeout 3 --max-time 8 -sS -o NUL -w \"%{http_code} %{http_version}\" --cacert "+Core.Quote(Core.PathOf("http3\\ca-bundle.crt"))+" https://www.youtube.com/";}
 public static async Task<Sample> Http(string name,string url,string kind,bool core,CancellationToken token,string proxy=null) {
  string body=Core.PathOf("native-probe-"+Guid.NewGuid().ToString("N")+".body");var s=new Sample {Target=name,Core=core,Seconds=6};
  try {string args=HttpArguments(proxy,body,url);var r=await Core.Run(Curl,args,token,9000);var p=r.Output.Trim().Split(' ');int code;double seconds;if(p.Length>=2&&int.TryParse(p[0],out code)&&double.TryParse(p[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out seconds)){s.Http=code;s.Seconds=seconds;}
   s.Success=r.Exit==0&&(kind=="empty"?s.Http==204:kind=="cdn"?new[]{200,403,404}.Contains(s.Http):kind=="any"?s.Http>0:s.Http==200);s.Error=r.Error.Trim();
   if(s.Success&&kind=="youtube")s.Success=Regex.IsMatch(File.ReadAllText(body),"ytInitial|INNERTUBE|youtube");
   if(s.Success&&kind=="jpeg"){var b=File.ReadAllBytes(body);s.Success=b.Length>1000&&b[0]==255&&b[1]==216;}
   if(s.Success&&kind=="gateway"){try {var o=Core.Read<Dictionary<string,object>>(body);s.Success=((string)o["url"]).StartsWith("wss://");}catch{s.Success=false;}}
  }catch(OperationCanceledException){throw;}catch(Exception e){s.Error=e.Message;}finally{if(File.Exists(body))File.Delete(body);}return s;
 }

 public static async Task<Sample> Quic(CancellationToken token) {
  var w=Stopwatch.StartNew();var s=new Sample {Target="YouTube QUIC HTTP/3 direct",Core=false};
  try {var r=await Core.Run(Core.PathOf("http3\\usr\\local\\bin\\curl.exe"),QuicArguments(),token,11000,Core.PathOf("http3\\bin"));s.Success=r.Exit==0&&r.Output.Trim()=="200 3";s.Error=r.Error;}catch(OperationCanceledException){throw;}catch(Exception e){s.Error=e.Message;}s.Seconds=w.Elapsed.TotalSeconds;return s;
 }
 public static async Task<IPAddress> Resolve(string host) {var task=Dns.GetHostAddressesAsync(host);if(await Task.WhenAny(task,Task.Delay(2500))!=task)throw new TimeoutException("DNS timeout");var ip=(await task).FirstOrDefault(a=>a.AddressFamily==AddressFamily.InterNetwork);if(ip==null)throw new Exception("Нет IPv4");return ip;}
 public static async Task<Sample> Stun(string host,int port,CancellationToken token,int timeoutMilliseconds=2200) {
  var s=new Sample {Target="UDP STUN direct: "+host};var w=Stopwatch.StartNew();try{token.ThrowIfCancellationRequested();var ip=await Resolve(host);using(var u=new UdpClient()){u.Connect(ip,port);byte[] b=new byte[20];b[1]=1;b[4]=0x21;b[5]=0x12;b[6]=0xA4;b[7]=0x42;byte[] transaction=new byte[12];using(var rng=RandomNumberGenerator.Create()){rng.GetBytes(transaction);}Array.Copy(transaction,0,b,8,12);await u.SendAsync(b,b.Length);var receive=u.ReceiveAsync();if(await Task.WhenAny(receive,Task.Delay(timeoutMilliseconds,token))!=receive){token.ThrowIfCancellationRequested();s.Error="Нет STUN-ответа";}else{byte[] a=(await receive).Buffer;s.Success=a.Length>=20&&a[0]==1&&a[1]==1&&a.Length-20==256*a[2]+a[3]&&a.Skip(4).Take(16).SequenceEqual(b.Skip(4));}}}catch(OperationCanceledException){throw;}catch(Exception e){s.Error=e.Message;}s.Seconds=w.Elapsed.TotalSeconds;return s;
 }
 public static async Task<Measurement> Measure(int rounds,CancellationToken token) {
  var m=new Measurement();for(int i=0;i<rounds;i++){token.ThrowIfCancellationRequested();m.Samples.AddRange(await Task.WhenAll(Http("YouTube","https://www.youtube.com/","youtube",true,token),Http("YouTube images","https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg","jpeg",true,token),Http("YouTube API","https://youtubei.googleapis.com/generate_204","empty",true,token),Http("Discord Gateway","https://discord.com/api/v10/gateway","gateway",true,token),Http("Discord CDN (TLS)","https://cdn.discordapp.com/","cdn",false,token)));}
  m.Samples.AddRange(await Task.WhenAll(Quic(token),Stun("stun.l.google.com",19302,token),Stun("stun.cloudflare.com",3478,token)));
  return m;
 }
 public static Task<Measurement> MeasureQuick(CancellationToken token){return MeasureQuick(token,tk=>Task.WhenAll(Http("YouTube","https://www.youtube.com/","youtube",true,tk),Http("YouTube images","https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg","jpeg",true,tk),Http("Discord Gateway","https://discord.com/api/v10/gateway","gateway",true,tk),Http("Discord CDN (TLS)","https://cdn.discordapp.com/","cdn",false,tk)),tk=>Stun("stun.l.google.com",19302,tk,QuickUdpTimeoutMs));}
 internal static async Task<Measurement> MeasureQuick(CancellationToken token,Func<CancellationToken,Task<Sample[]>> webProbe,Func<CancellationToken,Task<Sample>> udpProbe){token.ThrowIfCancellationRequested();var web=webProbe(token);var udp=udpProbe(token);await Task.WhenAll((Task)web,(Task)udp);var m=new Measurement();m.Samples.AddRange(await web);m.Samples.Add(await udp);return m;}
 public static Candidate[] Candidates() {return new[]{
  new Candidate {Id="fake-zero-split",Name="Fake + zero fake split",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_ts=-600000:tcp_ts_up:repeats=6","--lua-desync=fakedsplit:pos=1:pattern=0x00:tcp_ts=-600000:tcp_ts_up"}},
  new Candidate {Id="flowseal-2.0-fake-auto-alt4",Name="FAKE TLS AUTO ALT4 (TCP adaptation)",Lua=new[]{"--lua-desync=fake:blob=zero4:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6","--lua-desync=fake:blob=fake_default_tls:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5","--lua-desync=multisplit:pos=sld,sld+3,endhost-1:seqovl=600:seqovl_pattern=tls_google:ip_id=zero"}},
  new Candidate {Id="flowseal-2.0-alt14",Name="ALT14: TCP sequence + disorder",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=6","--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero"}},
  new Candidate {Id="host-mid-md5",Name="HostFakeSplit midhost MD5",Lua=new[]{"--lua-desync=hostfakesplit:host=www.google.com:midhost=midsld:tcp_md5"}},
  new Candidate {Id="host-mid-ts",Name="HostFakeSplit midhost TS",Lua=new[]{"--lua-desync=hostfakesplit:host=www.google.com:midhost=midsld:tcp_ts=-600000:tcp_ts_up"}},
  new Candidate {Id="fake-disorder-2",Name="Fake MD5 + split 2",Lua=new[]{"--lua-desync=fake:blob=fake_default_tls:tcp_md5:repeats=6","--lua-desync=multidisorder:pos=2,midsld"}},
  new Candidate {Id="current",Name="Текущая рабочая",Lua=new string[0]},new Candidate {Id="udp-2",Name="Текущая TLS + UDP repeats 2",Lua=new string[0]},new Candidate {Id="udp-6",Name="Текущая TLS + UDP repeats 6",Lua=new string[0]},
  new Candidate {Id="split",Name="Multisplit 1 + midsld",Lua=new[]{"--lua-desync=multisplit:pos=1,midsld"}},new Candidate {Id="disorder",Name="Multidisorder midsld",Lua=new[]{"--lua-desync=multidisorder:pos=midsld"}},
  new Candidate {Id="fake-md5",Name="Fake MD5 + disorder",Lua=new[]{"--lua-desync=fake:blob=fake_default_tls:tcp_md5:tcp_seq=-10000:repeats=6","--lua-desync=multidisorder:pos=1,midsld"}},
  new Candidate {Id="fake-ts",Name="Fake TS + split",Lua=new[]{"--lua-desync=fake:blob=tls_max:tcp_ts=-600000:tcp_ts_up:repeats=4","--lua-desync=multisplit:pos=1:seqovl=480:seqovl_pattern=stun2:tcp_ts_up"}},
  new Candidate {Id="host-ts",Name="HostFakeSplit TS",Lua=new[]{"--lua-desync=hostfakesplit:host=www.google.com:tcp_ts=-600000:tcp_ts_up:ip_id=0"}},new Candidate {Id="host-seq",Name="HostFakeSplit badseq",Lua=new[]{"--lua-desync=hostfakesplit:host=www.google.com:tcp_seq=-10000:tcp_md5"}},
  new Candidate {Id="simple-fake-google",Name="Simple Fake (оригинальный)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_ts=-600000:tcp_ts_up:repeats=6"}},
  new Candidate {Id="fake-fakedsplit",Name="Fake + FakeSplit (ALT)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_ts=-600000:tcp_ts_up:repeats=6","--lua-desync=fakedsplit:pos=2:repeats=6:tcp_ts=-600000:tcp_ts_up"}},
  new Candidate {Id="fake-badseq",Name="Fake + badseq multisplit (ALT4)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=6","--lua-desync=multisplit:tcp_seq=-10000:repeats=6"}},
  new Candidate {Id="fake-badseq-2",Name="Fake badseq +2 (ALT8)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tcp_seq=2:repeats=6"}},
  new Candidate {Id="split-652-google",Name="Multisplit 652 Google (ALT2)",Lua=new[]{"--lua-desync=multisplit:pos=2:seqovl=652:seqovl_pattern=tls_google"}},
  new Candidate {Id="split-681-google",Name="Multisplit 681 Google (ALT6)",Lua=new[]{"--lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google"}},
  new Candidate {Id="host-ya",Name="HostFakeSplit Ya.ru (ALT3)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tls_mod=rnd,dupsid,sni=ya.ru:tcp_ts=-600000:tcp_ts_up:repeats=6","--lua-desync=hostfakesplit:host=ya.ru:repeats=6:tcp_ts=-600000:tcp_ts_up"}},
  new Candidate {Id="host-ozon",Name="HostFakeSplit Ozon (ALT9)",Lua=new[]{"--lua-desync=hostfakesplit:host=ozon.ru:repeats=4:tcp_ts=-600000:tcp_ts_up:tcp_md5"}},
  new Candidate {Id="syndata-disorder",Name="SYN + Multidisorder (ALT5)",Lua=new[]{"--lua-desync=syndata:repeats=6","--lua-desync=multidisorder:pos=1,midsld:tcp_seq=-10000"}},
  new Candidate {Id="fake-auto",Name="Fake TLS Auto (оригинальный)",Lua=new[]{"--lua-desync=fake:blob=tls_google:tls_mod=rnd,dupsid,sni=www.google.com:tcp_seq=-10000:repeats=11","--lua-desync=multidisorder:pos=1,midsld:tcp_seq=-10000:repeats=11"}},
  new Candidate {Id="split-568-4pda",Name="Multisplit 568 4PDA (оригинальный)",Lua=new[]{"--lua-desync=multisplit:pos=1:seqovl=568:seqovl_pattern=tls_4pda"}}
 };}
 public static Candidate Find(string id) {return Candidates().FirstOrDefault(c=>c.Id==id);}
 public static string TuneBase(string text,Candidate c) {if(c.Id=="current")return Core.EnsureBlobs(text);if(c.Id.StartsWith("udp-")){string repeats=c.Id.Substring(4);text=Regex.Replace(text,@"(?m)(--lua-desync=fake:blob=(?:quic_google|discord_udp):repeats=)4\b",m=>m.Groups[1].Value+repeats);text=Regex.Replace(text,@"(?m)(--lua-desync=fake:blob=game_udp:repeats=)\d+(?=:payload=all|\s|$)",m=>m.Groups[1].Value+repeats);return text;}if(c.Id=="flowseal-2.0-fake-auto-alt4"&&!Regex.IsMatch(text,@"(?m)^--blob=zero4:"))text="--blob=zero4:0x00000000\r\n"+text;var sections=Regex.Split(text,@"(?m)^\s*--new\s*$");int changed=0;for(int i=0;i<sections.Length;i++)if(sections[i].Contains("--filter-l7=tls")&&sections[i].Contains("--payload=tls_client_hello")){sections[i]=Regex.Replace(sections[i],@"(?m)^\s*--lua-desync=[^\r\n]*\r?\n?","").TrimEnd()+"\r\n"+string.Join("\r\n",c.Lua)+"\r\n";changed++;}if(changed<2)throw new Exception("Не найдены TLS-профили");return Core.EnsureBlobs(string.Join("\r\n--new\r\n",sections));}
 public static async Task ApplyStrategy(string id,CancellationToken token) {var candidate=Find(id);if(candidate==null)throw new Exception("Неизвестная стратегия: "+id);var settings=Core.Load();settings.StrategyId=candidate.Id;settings.StrategyName=candidate.Name;await Core.Apply(settings,token,TuneBase(File.ReadAllText(Core.PathOf("manager-base.txt")),candidate));}
 public static Candidate Winner(IEnumerable<Candidate> results) {
  var valid=results.Where(c=>c.Measurement!=null&&c.Measurement.Valid).ToArray();var best=valid.OrderByDescending(c=>(double)c.Measurement.Good/c.Measurement.Samples.Count).ThenBy(c=>c.Measurement.P90).ThenBy(c=>c.Measurement.Median).FirstOrDefault();var current=valid.FirstOrDefault(c=>c.Id=="current");
  if(best!=null&&current!=null&&best!=current&&(double)best.Measurement.Good/best.Measurement.Samples.Count<=(double)current.Measurement.Good/current.Measurement.Samples.Count&&best.Measurement.P90>=current.Measurement.P90-Math.Max(.05,current.Measurement.P90*.15))return current;return best;
 }
 public static Task Tune(CancellationToken token,Action<int,string> progress) {return Task.Run(()=>{using(var mutex=new Mutex(false,@"Global\Zapret2AutoTune")){bool owned=false;try{try{owned=mutex.WaitOne(0);}catch(AbandonedMutexException){owned=true;}if(!owned)throw new Exception("Подбор уже работает");TuneOwned(token,progress).GetAwaiter().GetResult();}finally{if(owned)mutex.ReleaseMutex();}}});}
 static async Task TuneOwned(CancellationToken token,Action<int,string> progress) {
  Core.Guard();var backup=Core.Backup();Core.Write(Core.PathOf("native-tune-pending.json"),backup);File.WriteAllText(Core.PathOf("native-last-backup.txt"),backup.Directory);Core.Write(Core.PathOf("autotune-pending.json"),new {Native=true});
   bool safe=false;try {string original=File.ReadAllText(Path.Combine(backup.Directory,"manager-base.txt"));var settings=Core.Load();var candidates=Candidates();var measured=new List<Candidate>();
    for(int i=0;i<candidates.Length;i++){token.ThrowIfCancellationRequested();var c=candidates[i];progress(i*85/candidates.Length,"Стратегия "+(i+1)+"/"+candidates.Length+": "+c.Name);try{await Core.Apply(settings,token,TuneBase(original,c),true);if(Core.State()!="Running")Core.Control("On");await Task.Delay(300,token);c.Measurement=await MeasureQuick(token);measured.Add(c);progress((i+1)*85/candidates.Length,c.Name+": "+c.Measurement.Good+"/"+c.Measurement.Samples.Count+", P90 "+c.Measurement.P90.ToString("0.000")+" с");}catch(OperationCanceledException){throw;}catch(Exception e){c.Error=e.Message;measured.Add(c);progress((i+1)*85/candidates.Length,c.Name+": "+e.Message);}Core.Write(Core.PathOf("native-autotune-results.json"),measured);}
    var best=Winner(measured);if(best==null)throw new Exception("Ни одна стратегия не прошла обязательные проверки");progress(90,"Повторная проверка финалистов");var finalists=measured.Where(c=>c.Id=="current"||c==best).ToArray();foreach(var c in finalists){await Core.Apply(settings,token,TuneBase(original,c),true);if(Core.State()!="Running")Core.Control("On");c.Measurement=await Measure(3,token);}best=Winner(finalists);if(best==null)throw new Exception("Повторная проверка не пройдена");settings.StrategyId=best.Id;settings.StrategyName=best.Name;await Core.Apply(settings,token,TuneBase(original,best),true);if(backup.State!="Running")Core.Control("Off");using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Core.Service,true)){key.SetValue("Start",backup.Start);}Core.Write(Core.PathOf("native-autotune-results.json"),measured);progress(100,"Выбрана стратегия: "+best.Name);safe=true;
   }catch{Core.Restore(backup);safe=true;throw;}finally{if(safe){File.Delete(Core.PathOf("autotune-pending.json"));File.Delete(Core.PathOf("native-tune-pending.json"));}}
 }
 public static void Recover(){Recover(false);}
 public static void RecoverInterrupted(){Recover(true);}
 static void Recover(bool pendingOnly){
  using(var mutex=new Mutex(false,@"Global\Zapret2AutoTune")){bool own=false;try{
   try{own=mutex.WaitOne(0);}catch(AbandonedMutexException){own=true;}
   if(!own)throw new Exception("Автоподбор ещё работает. Дождитесь его завершения и повторите операцию.");
   string journal=Core.PathOf("autotune-pending.json");if(pendingOnly&&!File.Exists(journal))return;
   string snapshotFile=Core.PathOf("native-tune-pending.json");Snapshot snap;
   if(File.Exists(snapshotFile))snap=Core.Read<Snapshot>(snapshotFile);
   else{string pointer=Core.PathOf("native-last-backup.txt");if(!File.Exists(pointer))throw new Exception("Не найдена копия для восстановления после прерванного автоподбора.");snap=Core.Read<Snapshot>(Path.Combine(File.ReadAllText(pointer).Trim(),"native-manifest.json"));}
   Core.Restore(snap);if(File.Exists(journal))File.Delete(journal);if(File.Exists(snapshotFile))File.Delete(snapshotFile);
  }finally{if(own)mutex.ReleaseMutex();}}
 }
}
}
