using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.NetworkInformation;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace ZapretManager {
public class Settings {
 public string Game="off", IPSet="none", DiscordFake="ACTIVE_DISCORD_UDP.bin", DiscordVoiceMode="standard", GameFake="ACTIVE_GAME_UDP.bin", StrategyId="current", StrategyName="Текущая рабочая", YouTubeWsMode="ws-disorder";
 public bool AutoCheck=false, AutoStart=true, YouTubeWs=false;
}
public class CommandResult { public int Exit; public string Output, Error; }
public class Snapshot { public string Directory, State, ImagePath; public int Start; }
public static class Core {
 [System.Runtime.InteropServices.DllImport("advapi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]static extern IntPtr OpenSCManager(string machine,string database,uint access);
 [System.Runtime.InteropServices.DllImport("advapi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateService(IntPtr manager,string name,string display,uint access,uint type,uint start,uint error,string binary,string group,IntPtr tag,string dependencies,string account,string password);
 [System.Runtime.InteropServices.DllImport("advapi32.dll")]static extern bool CloseServiceHandle(IntPtr handle);
 [System.Runtime.InteropServices.DllImport("advapi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]static extern IntPtr OpenService(IntPtr manager,string name,uint access);
 [System.Runtime.InteropServices.DllImport("advapi32.dll",SetLastError=true)]static extern bool QueryServiceStatusEx(IntPtr service,int level,IntPtr buffer,int size,out int needed);
 [System.Runtime.InteropServices.DllImport("advapi32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]static extern bool ChangeServiceConfig(IntPtr service,uint type,uint start,uint error,string binary,string group,IntPtr tag,string dependencies,string account,string password,string display);
 public static void ConfigureService(string name,string binary=null,uint start=0xffffffff,string[] dependencies=null){IntPtr manager=OpenSCManager(null,null,1);if(manager==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();try{IntPtr service=OpenService(manager,name,2);if(service==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();try{string deps=dependencies==null?null:string.Join("\0",dependencies)+"\0\0";if(!ChangeServiceConfig(service,0xffffffff,start,0xffffffff,binary,null,IntPtr.Zero,deps,null,null,null))throw new System.ComponentModel.Win32Exception();}finally{CloseServiceHandle(service);}}finally{CloseServiceHandle(manager);}}
 public static void Preflight(){foreach(string file in new[]{"winws2.exe","cygwin1.dll","WinDivert.dll","WinDivert64.sys","app\\Zapret2Service.exe"})if(!File.Exists(PathOf(file)))throw new FileNotFoundException("Отсутствует "+file+". Повторите установку полного установщика (не отдельного EXE приложения). Файл мог быть удалён или заблокирован.",PathOf(file));string manifest=PathOf("runtime-sha256.json");if(File.Exists(manifest)){var hashes=Read<Dictionary<string,string>>(manifest);foreach(var h in hashes){if(!File.Exists(PathOf(h.Key)))throw new FileNotFoundException("Отсутствует компонент "+h.Key+". Запустите установщик для восстановления.");using(var sha=System.Security.Cryptography.SHA256.Create())using(var stream=File.OpenRead(PathOf(h.Key))){string actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");if(!string.Equals(actual,h.Value,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Компонент "+h.Key+" повреждён или имеет несовместимую версию. Запустите новый установщик для восстановления.");}}}}
 public static void StopOrphanEngine(){foreach(var p in Process.GetProcessesByName("winws2")){using(p){string exe;try{exe=p.MainModule.FileName;}catch{continue;}if(!string.Equals(Path.GetFullPath(exe),PathOf("winws2.exe"),StringComparison.OrdinalIgnoreCase))continue;p.Kill();if(!p.WaitForExit(8000))throw new System.TimeoutException("Старая копия winws2 ещё завершает работу");}}}
 static int ServicePID(){return GetServicePID(Service);} public static int GetServicePID(string name){IntPtr manager=OpenSCManager(null,null,1);if(manager==IntPtr.Zero)return 0;try{IntPtr service=OpenService(manager,name,4);if(service==IntPtr.Zero)return 0;try{IntPtr b=System.Runtime.InteropServices.Marshal.AllocHGlobal(36);try{int needed;return QueryServiceStatusEx(service,0,b,36,out needed)?System.Runtime.InteropServices.Marshal.ReadInt32(b,28):0;}finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(b);}}finally{CloseServiceHandle(service);}}finally{CloseServiceHandle(manager);}}
 [System.Runtime.InteropServices.DllImport("iphlpapi.dll",SetLastError=true)]static extern uint GetIpForwardTable(IntPtr table,ref int size,bool order);
 public static HashSet<int> InternetInterfaces(){var result=new HashSet<int>();int size=0;GetIpForwardTable(IntPtr.Zero,ref size,false);if(size<4)return result;IntPtr buffer=System.Runtime.InteropServices.Marshal.AllocHGlobal(size);try{if(GetIpForwardTable(buffer,ref size,false)!=0)return result;int count=System.Runtime.InteropServices.Marshal.ReadInt32(buffer);int best=int.MaxValue,bestIndex=-1;var halves=new Dictionary<int,int>();for(int n=0;n<count;n++){int offset=4+n*56;uint dest=unchecked((uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer,offset));uint mask=unchecked((uint)System.Runtime.InteropServices.Marshal.ReadInt32(buffer,offset+4));int idx=System.Runtime.InteropServices.Marshal.ReadInt32(buffer,offset+16);int metric=System.Runtime.InteropServices.Marshal.ReadInt32(buffer,offset+36);if(mask==0&&dest==0&&metric<best){best=metric;bestIndex=idx;}if(mask==128&&(dest==0||dest==128)){int bit=dest==0?1:2;halves[idx]=(halves.ContainsKey(idx)?halves[idx]:0)|bit;}}foreach(var h in halves)if(h.Value==3)result.Add(h.Key);if(result.Count==0&&bestIndex>=0)result.Add(bestIndex);return result;}finally{System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);}}
 public static string Root=FindRoot(); public static string FindRoot(){string candidate=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));return (File.Exists(Path.Combine(candidate,"winws2.exe"))||File.Exists(Path.Combine(candidate,"manager-base.template")))?candidate:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"zapret2");}
 public static readonly SemaphoreSlim OperationGate=new SemaphoreSlim(1,1);
 public static string Service="zapret2";
 public static void CreateAuxService(string name,string binary){IntPtr manager=OpenSCManager(null,null,3);if(manager==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();try{IntPtr s=CreateService(manager,name,"Zapret 2 — исключения приложений",0xF01FF,0x10,3,1,binary,null,IntPtr.Zero,null,null,null);if(s==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();CloseServiceHandle(s);}finally{CloseServiceHandle(manager);}}
 public static JavaScriptSerializer Json=new JavaScriptSerializer { MaxJsonLength=10000000 };
 public static string PathOf(string p) { return Path.Combine(Root,p); }
 public static string ReadShared(string path){for(int n=0;;n++){try{using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(file,Encoding.UTF8,true))return reader.ReadToEnd();}catch(IOException){if(n>=5)throw;Thread.Sleep(20*(n+1));}}}
 public static T Read<T>(string path) { return new JavaScriptSerializer { MaxJsonLength=10000000 }.Deserialize<T>(ReadShared(path)); }
 public static void AtomicWrite(string path,byte[] content) {
  string full=Path.GetFullPath(path),directory=Path.GetDirectoryName(Path.GetFullPath(path));Directory.CreateDirectory(directory);string temp=full+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(content,0,content.Length);stream.Flush(true);}
   for(int attempt=0;;attempt++){try{if(File.Exists(full))File.Replace(temp,full,null);else File.Move(temp,full);return;}catch(IOException){if(attempt>=5)throw;Thread.Sleep(20*(attempt+1));}}
  }finally{if(File.Exists(temp))try{File.Delete(temp);}catch{}}
 }
 public static void AtomicWriteText(string path,string content,Encoding encoding){AtomicWrite(path,encoding.GetBytes(content));}
 public static void Write(string path,object value){AtomicWriteText(path,new JavaScriptSerializer {MaxJsonLength=10000000}.Serialize(value),new UTF8Encoding(false));}
 public static Settings Load() { return File.Exists(PathOf("manager-settings.json"))?Read<Settings>(PathOf("manager-settings.json")):new Settings(); }
 public static string EnsureBlobs(string text) {
  foreach(var blob in new[]{"tls_google|tls_clienthello_www_google_com.bin","tls_4pda|tls_clienthello_4pda_to.bin","stun|stun.bin"}) {
   string name=blob.Split('|')[0],file=blob.Split('|')[1];
   bool used=text.Contains("blob="+name+":")||text.Contains("seqovl_pattern="+name)||text.Contains("pattern="+name);
   bool declared=Regex.IsMatch(text,@"(?m)^--blob="+Regex.Escape(name)+":");
   if(used&&!declared)text="--blob="+name+":"+Quote(PathOf("files\\"+file))+"\r\n"+text;
  }
  return text;
 }
 public static void Guard() { if(File.Exists(PathOf("autotune-pending.json"))) Network.RecoverInterrupted(); }
 public static string State() { using(var s=new ServiceController(Service)) { try{return s.Status.ToString();}catch{return "NotInstalled";} } }
 public static async Task<CommandResult> Run(string exe,string args,CancellationToken token,int timeout=15000,string extraPath=null,string workingDirectory=null) {
  var pi=new ProcessStartInfo(exe,args) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
  if(workingDirectory!=null)pi.WorkingDirectory=workingDirectory;
  if(extraPath!=null)pi.EnvironmentVariables["PATH"]=extraPath+";"+Environment.GetEnvironmentVariable("PATH");
  using(var p=new Process {StartInfo=pi}) { p.Start(); var stdout=p.StandardOutput.ReadToEndAsync(); var stderr=p.StandardError.ReadToEndAsync(); var watch=Stopwatch.StartNew();
   try { while(!p.HasExited) { token.ThrowIfCancellationRequested(); if(watch.ElapsedMilliseconds>timeout)throw new System.TimeoutException(exe+": истекло время ожидания"); await Task.Delay(50,token); }
    return new CommandResult {Exit=p.ExitCode,Output=await stdout,Error=await stderr};
   } finally { if(!p.HasExited) { try{p.Kill();p.WaitForExit(3000);}catch{} } }
  }
 }
 public static string Quote(string s) { if(s.Contains("\"") || s.Contains("\n") || s.Contains("\r"))throw new ArgumentException("Недопустимое значение");return "\""+s+"\""; }
 public static string Build(Settings s,string baseText=null) {
  if(!new[]{"off","tcp","udp","all"}.Contains(s.Game) || !new[]{"none","loaded","any"}.Contains(s.IPSet))throw new ArgumentException("Неизвестный фильтр");
  if(!new[]{"standard","flowseal-exp"}.Contains(s.DiscordVoiceMode))throw new ArgumentException("Неизвестный режим голоса Discord");
  if(Path.GetFileName(s.DiscordFake)!=s.DiscordFake || !File.Exists(PathOf("files\\"+s.DiscordFake)))s.DiscordFake="ACTIVE_DISCORD_UDP.bin";
  if(Path.GetFileName(s.GameFake)!=s.GameFake || !File.Exists(PathOf("files\\"+s.GameFake)))s.GameFake="ACTIVE_GAME_UDP.bin";
  foreach(string fake in new[]{s.DiscordFake,s.GameFake}) if(!File.Exists(PathOf("files\\"+fake)))throw new ArgumentException("Файл фейка отсутствует: "+fake);
  string text=EnsureDiscordMediaProfile(baseText??File.ReadAllText(PathOf("manager-base.txt")));
  if(s.DiscordVoiceMode=="flowseal-exp"){
   string pattern=@"(?m)^--filter-udp=19294-19344,50000-50100 --filter-l7=discord,stun,unknown\s*\r?\n--out-range=-n4 --payload=all\r?\n--lua-desync=fake:blob=quic_google:repeats=4\r?\n--lua-desync=fake:blob=discord_udp:repeats=4\r?\n--new\r?\n--filter-l7=stun,discord\s*\r?\n\s*--payload=stun,discord_ip_discovery\s*\r?\n\s*--lua-desync=fake:blob=0x0+:repeats=2";
   string replacement="--filter-udp=19294-19344,50000-50100 --filter-l7=discord,stun,unknown\r\n--out-range=a --payload=discord_ip_discovery,stun\r\n--lua-desync=fake:blob=quic_google2:repeats=6\r\n--lua-desync=fake:blob=quic_google3:repeats=1\r\n--lua-desync=udplen:increment=32:min=1200:max=1300\r\n--out-range=-n4\r\n--payload=unknown\r\n--lua-desync=fake:blob=quic_google2:repeats=6\r\n--lua-desync=fake:blob=quic_google3:repeats=1\r\n--lua-desync=udplen:increment=32:min=1200:max=1300";
   int replaced=0;text=Regex.Replace(text,pattern,m=>{replaced++;return replacement;});if(replaced!=1)throw new InvalidOperationException("Не удалось безопасно заменить стандартный профиль Discord Voice");
   foreach(string blob in new[]{"quic_initial_www_google_com_2.bin","quic_initial_www_google_com_3.bin"})if(!File.Exists(PathOf("files\\"+blob)))throw new FileNotFoundException("Отсутствует blob для режима Discord Voice EXP: "+blob,PathOf("files\\"+blob));
   text="--blob=quic_google2:"+Quote(PathOf("files\\quic_initial_www_google_com_2.bin"))+"\r\n--blob=quic_google3:"+Quote(PathOf("files\\quic_initial_www_google_com_3.bin"))+"\r\n"+text;
  }
  text=text.Replace("files\\ACTIVE_DISCORD_UDP.bin","files\\"+s.DiscordFake);
  foreach(string blob in new[]{"quic_google","discord_udp"})text=text.Replace("--lua-desync=fake:blob="+blob+":repeats=4","--lua-desync=fake:blob="+blob+":repeats=4:payload=all");
  string ex="--hostlist-exclude="+Quote(PathOf("lists\\list-exclude.txt"))+" --hostlist-exclude="+Quote(PathOf("lists\\list-exclude-user.txt"))+" --hostlist-exclude-domains=discord.media --ipset-exclude="+Quote(PathOf("lists\\ipset-exclude.txt"))+" --ipset-exclude="+Quote(PathOf("lists\\ipset-exclude-user.txt"));
  string gameEx="--hostlist-exclude-domains=discord.media --ipset-exclude="+Quote(PathOf("lists\\ipset-exclude.txt"))+" --ipset-exclude="+Quote(PathOf("lists\\ipset-exclude-user.txt"));
  string scope=s.IPSet=="loaded"?"--ipset="+Quote(PathOf("lists\\ipset-all.txt")):"";
  if(s.IPSet!="none") {
   text+="\r\n--new\r\n--filter-tcp=80,443,8443 "+scope+" "+ex+" --out-range=-d10 --payload=tls_client_hello,http_req\r\n--lua-desync=fake:blob=tls_max:tcp_ts=-600000:tcp_ts_up:repeats=4\r\n--lua-desync=multisplit:pos=1:seqovl=480:seqovl_pattern=stun2:tcp_ts_up\r\n--new\r\n--filter-udp=443 "+scope+" "+ex+" --payload=quic_initial --lua-desync=fake:blob=quic_google:repeats=11\r\n";
   if(s.Game=="tcp"||s.Game=="all") {text=text.Replace("--wf-tcp-out=80,443,2053,2083,2087,2096,8443","--wf-tcp-out=80,443,1024-65535");text+="\r\n--new\r\n--filter-tcp=1024-65535 "+scope+" "+ex+" --out-range=-n4 --payload=all\r\n--lua-desync=fake:blob=tls_max:tcp_ts=-600000:tcp_ts_up:repeats=8\r\n--lua-desync=multisplit:pos=1:seqovl=664:seqovl_pattern=tls_max:tcp_ts_up\r\n";}
   if(s.Game=="udp"||s.Game=="all") {text=text.Replace("--wf-udp-out=19294-19344,50000-50100","--wf-udp-out=443,1024-65535");text="--blob=game_udp:@"+Quote(PathOf("files\\"+s.GameFake))+"\r\n"+text;text+="\r\n--new\r\n--filter-udp=1024-65535 "+scope+" "+gameEx+" --out-range=-n4 --payload=all\r\n--lua-desync=fake:blob=quic_google:repeats=5\r\n--lua-desync=fake:blob=game_udp:repeats=5\r\n";}
  }
  if(s.YouTubeWs) {
   if(!new[]{"ws-disorder","ws-disorder2","ws-fake"}.Contains(s.YouTubeWsMode))throw new ArgumentException("Неизвестный режим YouTube WS");
   text="--wf-tcp-empty=1\r\n--ipcache-hostname=1\r\n--lua-init=@"+Quote(PathOf("lua\\wssize-compensate.lua"))+" --lua-init=@"+Quote(PathOf("lua\\wssize-retry.lua"))+"\r\n"+text;
   if(s.YouTubeWsMode=="ws-fake")text="--blob=gz:0x00000000\r\n"+text;
   text+="\r\n--new\r\n--name=\"YouTube WS\"\r\n--filter-tcp=443 "+ex+"\r\n--hostlist-domains=googlevideo.com\r\n--payload=all\r\n--in-range=-s1\r\n--lua-desync=wssize_first_retry\r\n--lua-desync=wssize_compensate\r\n--in-range=x\r\n--lua-desync=wssize:wsize=1:scale=1\r\n--payload=tls_client_hello\r\n";
   if(s.YouTubeWsMode=="ws-disorder2")text+="--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero\r\n";
   if(s.YouTubeWsMode=="ws-fake")text+="--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5\r\n--lua-desync=multidisorder:pos=1,midsld:ip_id=zero\r\n";
   text+="--new\r\n";
  }
  foreach(string part in new[]{"blob=tls_max:tcp_ts=-600000:tcp_ts_up:repeats=8","pos=1:seqovl=664:seqovl_pattern=tls_max:tcp_ts_up","blob=quic_google:repeats=5","blob=game_udp:repeats=5"})text=text.Replace(part,part+":payload=all");
  return EnsureBlobs(text);
 }
 static string EnsureDiscordMediaProfile(string text) {
  var workflow=Regex.Match(text,@"(?m)^--wf-tcp-out=([^\r\n]*)");string[] mediaPorts={"2053","2083","2087","2096","8443"};if(text.Contains("--name=\"Discord Media\"")||!workflow.Success||!workflow.Groups[1].Value.Split(',').Any(port=>mediaPorts.Contains(port.Trim())||port.Trim()=="1024-65535"||port.Trim()=="*"))return text;
  var generic=Regex.Match(text,@"(?m)^--filter-tcp=443,2053,2083,2087,2096,8443 --filter-l7=tls[^\r\n]*");
  if(generic.Success&&!generic.Value.Contains("--hostlist-exclude-domains=discord.media"))text=text.Substring(0,generic.Index)+generic.Value+" --hostlist-exclude-domains=discord.media"+text.Substring(generic.Index+generic.Length);
  string profile="--name=\"Discord Media\"\r\n--filter-tcp=2053,2083,2087,2096,8443\r\n--hostlist-domains=discord.media\r\n--payload=tls_client_hello\r\n--lua-desync=fake:blob=tls_google:tcp_ts=-600000:repeats=8\r\n--lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google";
  string trimmed=text.TrimEnd();string separator=trimmed.EndsWith("--new",StringComparison.Ordinal)?"\r\n":"\r\n--new\r\n";return trimmed+separator+profile+"\r\n";
 }
 public static async Task Validate(string text,CancellationToken token) {
  string f=PathOf("native-check-"+Guid.NewGuid().ToString("N")+".txt");File.WriteAllText(f,"--dry-run\r\n--wf-dup-check=0\r\n"+text,Encoding.ASCII);
  try {var r=await Run(PathOf("winws2.exe"),"@"+Path.GetFileName(f),token,workingDirectory:Root);if(r.Exit==unchecked((int)0xC0000142)){await Task.Delay(500,token);r=await Run(PathOf("winws2.exe"),"@"+Path.GetFileName(f),token,workingDirectory:Root);}if(r.Exit!=0){File.Copy(f,PathOf("native-last-rejected.txt"),true);throw new InvalidOperationException((r.Exit==unchecked((int)0xC0000142)?"Движок winws2 не запустился: ошибка инициализации DLL (exit=0xC0000142). Используйте «Проверить и исправить».":"winws2 отклонил конфигурацию (exit="+r.Exit+"):")+"\\n"+r.Output+r.Error);}}finally{File.Delete(f);}
 }
 public static void Image(string text) {ConfigureService(Service,Quote(ServicePaths.Host)+" --engine-service "+Service);}
 public static void Startup(bool auto) {ConfigureService(Service,start:auto?2u:3u);}
 public static void Control(string mode) {
  if(mode=="Restart"){Control("Off");Control("On");return;}
  using(var s=new ServiceController(Service)) {
   if(mode=="On") {
    Preflight();if(State()=="NotInstalled")throw new InvalidOperationException("Служба не установлена. Нажмите «Установить».");string image;using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service))image=(string)key.GetValue("ImagePath","");string expected=Quote(ServicePaths.Host)+" --engine-service "+Service;if(!string.Equals(image,expected,StringComparison.OrdinalIgnoreCase)){if(!ServicePaths.Known(image,true))throw new InvalidOperationException("Имя службы занято неизвестной программой: "+image);if(s.Status!=ServiceControllerStatus.Stopped){Control("Off");s.Refresh();}ConfigureService(Service,expected);}
    if(Service=="zapret2"||Exclusions.Testing)Exclusions.Ensure().GetAwaiter().GetResult();
    if(Service=="zapret2") {using(var old=new ServiceController("zapret")){try{if(old.Status!=ServiceControllerStatus.Stopped){old.Stop();old.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(15));}using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\zapret",true)){if(k!=null)k.SetValue("Start",4);}}catch(InvalidOperationException){}}}
    using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service)){if(Convert.ToInt32(k.GetValue("Start"))==4)ConfigureService(Service,start:3);}
    try{if(s.Status!=ServiceControllerStatus.Running){StopOrphanEngine();s.Start();}s.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(55));}catch(Exception e){string health=PathOf(Service+"-engine-status.json");if(File.Exists(health)){var h=Read<EngineHealth>(health);if(h.Error!="")throw new Exception(h.Error,e);}throw new Exception("Не удалось запустить службу: "+e.Message+". См. engine-service.log и диагностику.",e);}Thread.Sleep(300);s.Refresh();if(s.Status!=ServiceControllerStatus.Running)throw new Exception("Служба завершилась после запуска. См. engine-service.log");
   } else {int pid=ServicePID();if(s.Status!=ServiceControllerStatus.Stopped)s.Stop();s.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(15));if(pid>0){try{using(var old=Process.GetProcessById(pid)){if(!old.WaitForExit(10000))throw new System.TimeoutException("Процесс службы ещё завершает работу. Повторите запуск позже.");}}catch(ArgumentException){}}}
  }
  if(mode!="On"&&(Service=="zapret2"||Exclusions.Testing))Exclusions.Stop();
 }
 public static Snapshot Backup() {
  string dir=PathOf("native-backups\\"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(dir);
  foreach(string f in new[]{"manager-base.txt","config.txt","manager-settings.json"})File.Copy(PathOf(f),Path.Combine(dir,f));
  if(File.Exists(PathOf("app-exclusions.json")))File.Copy(PathOf("app-exclusions.json"),Path.Combine(dir,"app-exclusions.json"));
  var snap=new Snapshot {Directory=dir,State=State(),Start=3,ImagePath=""};using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service)){if(k!=null){snap.Start=Convert.ToInt32(k.GetValue("Start"));snap.ImagePath=(string)k.GetValue("ImagePath");}}
  Write(Path.Combine(dir,"native-manifest.json"),snap);return snap;
 }
 public static void Restore(Snapshot snap) {
  string full=Path.GetFullPath(snap.Directory);if(!full.StartsWith(Path.GetFullPath(PathOf("native-backups"))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("Недопустимая резервная копия");
  if(State()!="NotInstalled")Control("Off");foreach(string f in new[]{"manager-base.txt","config.txt","manager-settings.json"})AtomicWrite(PathOf(f),File.ReadAllBytes(Path.Combine(full,f)));
  string restoredSettings=File.ReadAllText(PathOf("manager-settings.json"));
  if(restoredSettings.Contains("\"GameUdpPreset\"")){
   var migrated=Load();string rebuilt=Build(migrated);Validate(rebuilt,CancellationToken.None).GetAwaiter().GetResult();
   AtomicWriteText(PathOf("config.txt"),rebuilt+"\r\n",Encoding.ASCII);Write(PathOf("manager-settings.json"),migrated);
  }
  using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service,true)){if(k!=null){ConfigureService(Service,snap.ImagePath,start:3);}}
  if(File.Exists(Path.Combine(full,"app-exclusions.json")))AtomicWrite(PathOf("app-exclusions.json"),File.ReadAllBytes(Path.Combine(full,"app-exclusions.json")));
  if(snap.State=="Running")Control("On");using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Service,true)){if(k!=null)ConfigureService(Service,start:(uint)snap.Start);}
 }
 public static async Task Apply(Settings settings,CancellationToken token,string baseText=null,bool tuning=false) {
  if(!tuning)Guard();string text=Build(settings,baseText);await Validate(text,token);token.ThrowIfCancellationRequested();var backup=Backup();
  try {if(backup.State=="Running")Control("Off");if(baseText!=null)AtomicWriteText(PathOf("manager-base.txt"),baseText,Encoding.ASCII);AtomicWriteText(PathOf("config.txt"),text+"\r\n",Encoding.ASCII);if(backup.State!="NotInstalled"){Image(text);Startup(settings.AutoStart);}Write(PathOf("manager-settings.json"),settings);if(backup.State=="Running")Control("On");}
  catch{Restore(backup);throw;}
 }
 public static async Task Install(CancellationToken token) {
  Guard();var s=Load();var text=Build(s);await Validate(text,token);
  if(State()=="NotInstalled"){
   byte[] oldConfig=File.Exists(PathOf("config.txt"))?File.ReadAllBytes(PathOf("config.txt")):null;
   await InstallServiceTransaction(()=>{
    IntPtr manager=OpenSCManager(null,null,3);if(manager==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
    try{IntPtr handle=CreateService(manager,Service,"zapret 2 DPI bypass",0xF01FF,0x10,s.AutoStart?2u:3u,1,Quote(ServicePaths.Host)+" --engine-service "+Service,null,IntPtr.Zero,null,null,null);if(handle==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();CloseServiceHandle(handle);}
    finally{CloseServiceHandle(manager);}return Task.CompletedTask;
   },()=>{AtomicWriteText(PathOf("config.txt"),text+"\r\n",Encoding.ASCII);Control("On");return Task.CompletedTask;},async()=>{
    try{var removed=await Run(Path.Combine(Environment.SystemDirectory,"sc.exe"),"delete "+Service,CancellationToken.None);if(removed.Exit!=0&&State()!="NotInstalled")throw new Exception("Не удалось удалить незапущенную службу после ошибки установки: "+removed.Output+removed.Error);}
    finally{RestoreInstallConfig(PathOf("config.txt"),oldConfig);}
   });
  }else{await Apply(s,token);Control("On");}
 }
 internal static async Task InstallServiceTransaction(Func<Task> create,Func<Task> start,Func<Task> rollback){
  await create();
  Exception startError=null;try{await start();}catch(Exception e){startError=e;}
  if(startError==null)return;
  try{await rollback();}catch(Exception rollbackError){throw new AggregateException("Запуск службы не удался, и откат не завершился.",startError,rollbackError);}
  System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(startError).Throw();
 }
 internal static void RestoreInstallConfig(string path,byte[] backup){if(backup==null){if(File.Exists(path))File.Delete(path);}else AtomicWrite(path,backup);}
 public static async Task Remove(CancellationToken token) {Guard();if(State()!="NotInstalled"){Control("Off");var r=await Run(Path.Combine(Environment.SystemDirectory,"sc.exe"),"delete "+Service,token);if(r.Exit!=0)throw new Exception(r.Output+r.Error);}if(Service=="zapret2")await Exclusions.Remove();}
 public static string Proxy() {using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")){if(k==null||Convert.ToInt32(k.GetValue("ProxyEnable",0))!=1)return "";string p=(string)k.GetValue("ProxyServer","");Match m=Regex.Match(p,@"^(?:127\.0\.0\.1|localhost):(\d+)$");if(m.Success&&!IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==int.Parse(m.Groups[1].Value)))return "";return p;}}
 public static string Context() {
  var parts=new List<string>();string proxy=Proxy();if(proxy!="")parts.Add("Proxy включён: "+proxy);
  var active=InternetInterfaces();foreach(var n in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up)) {
   bool virtualVpn=n.NetworkInterfaceType==NetworkInterfaceType.Tunnel||n.NetworkInterfaceType==NetworkInterfaceType.Ppp||Regex.IsMatch(n.Name+" "+n.Description,"wireguard|wintun|openvpn|vpn|tun|tap",RegexOptions.IgnoreCase);
   if(virtualVpn&&n.Supports(NetworkInterfaceComponent.IPv4)){try{var ipv4=n.GetIPProperties().GetIPv4Properties();if(ipv4!=null&&active.Contains(ipv4.Index))parts.Add("VPN включён: "+n.Name);}catch(NetworkInformationException){}}
  }
  return string.Join(" | ",parts);
 }
 public static Task<string> Fetch(string url){return Downloads.Fetch(url,CancellationToken.None);}
 public static int ValidateIPSet(string text) {int count=0;foreach(string raw in Regex.Split(text,@"\r?\n")){string l=raw.Trim();if(l==""||l.StartsWith("#"))continue;var p=l.Split('/');IPAddress ip;int prefix;if(p.Length>2||!IPAddress.TryParse(p[0],out ip)|| (p.Length==2&&(!int.TryParse(p[1],out prefix)||prefix<0||prefix>(ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork?32:128))))throw new Exception("Некорректный IP: "+l);count++;}if(count==0)throw new Exception("Пустой IPSet");return count;}
 public static async Task<string> UpdateIPs(CancellationToken token){Guard();var text=await Downloads.IPSet(token);token.ThrowIfCancellationRequested();return await ReplaceIPSet(text,token,()=>Apply(Load(),token));}
 internal static async Task<string> ReplaceIPSet(string text,CancellationToken token,Func<Task> apply){token.ThrowIfCancellationRequested();int count=ValidateIPSet(text);string f=PathOf("lists\\ipset-all.txt");Directory.CreateDirectory(Path.GetDirectoryName(f));byte[] old=File.Exists(f)?File.ReadAllBytes(f):null;if(old!=null)AtomicWrite(f+".native-backup",old);try{AtomicWriteText(f,text,Encoding.ASCII);await apply();token.ThrowIfCancellationRequested();}catch{if(old==null){if(File.Exists(f))File.Delete(f);}else AtomicWrite(f,old);throw;}return "IPSet обновлён: "+count;}
 public static string MergeHosts(string original,string update){var domains=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var lines=new List<string>();foreach(var raw in Regex.Split(update,@"\r?\n")){string l=raw.Split('#')[0].Trim();if(l=="")continue;string[] p=Regex.Split(l,@"\s+");IPAddress ip;if(p.Length<2||!IPAddress.TryParse(p[0],out ip)||p.Skip(1).Any(d=>!Regex.IsMatch(d,@"^[a-zA-Z0-9][a-zA-Z0-9.-]+$")))throw new Exception("Некорректный hosts");foreach(string d in p.Skip(1))domains.Add(d);lines.Add(l);}if(lines.Count==0)throw new Exception("Пустой hosts");var kept=new List<string>();foreach(string l in Regex.Split(Regex.Replace(original,@"(?ms)^# BEGIN ZAPRET2 MANAGER\r?\n.*?^# END ZAPRET2 MANAGER\r?\n?",""),@"\r?\n")){var p=Regex.Split(l.Split('#')[0].Trim(),@"\s+");if(p.Length<2){kept.Add(l);continue;}var left=p.Skip(1).Where(d=>!domains.Contains(d)).ToArray();if(left.Length==p.Length-1)kept.Add(l);else if(left.Length>0)kept.Add(p[0]+" "+string.Join(" ",left));}return string.Join("\r\n",kept).TrimEnd()+"\r\n\r\n# BEGIN ZAPRET2 MANAGER\r\n"+string.Join("\r\n",lines)+"\r\n# END ZAPRET2 MANAGER\r\n";}
 public static async Task<string> Updates(){string json=await Fetch("https://api.github.com/repos/bol-van/zapret-win-bundle/contents/zapret-winws/winws2.exe");var m=ReadDictionary(json);byte[] b=File.ReadAllBytes(PathOf("winws2.exe"));byte[] header=Encoding.ASCII.GetBytes("blob "+b.Length+"\0");using(var sha=System.Security.Cryptography.SHA1.Create()){string hash=BitConverter.ToString(sha.ComputeHash(header.Concat(b).ToArray())).Replace("-","").ToLowerInvariant();return hash==(string)m["sha"]?"Установлен текущий официальный winws2.":"Доступен новый winws2: https://github.com/bol-van/zapret-win-bundle";}}
 static Dictionary<string,object> ReadDictionary(string s){return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(s);}
}
}

