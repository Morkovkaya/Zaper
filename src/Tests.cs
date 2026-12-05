using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager {
public static class Tests {
 static List<string> lines=new List<string>();static int failures;
 static IEnumerable<Control> Walk(Control parent){foreach(Control c in parent.Controls){yield return c;foreach(var child in Walk(c))yield return child;}}
 static void Check(bool ok,string name){lines.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;}
 public static void Preview(Form form){PreviewConvenience(form);Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests"));if(form is MainForm)((MainForm)form).CapturePages(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests"));using(var b=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(b,new Rectangle(Point.Empty,form.Size));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","app-preview.png"));}}
 public static void PreviewExclusions(){using(var f=new ExclusionForm()){f.Show();Application.DoEvents();using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","exclusions-preview.png"));}f.Close();}}
 public static void PreviewConvenience(Form owner){
  string directory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests");Directory.CreateDirectory(directory);
  Form[] forms={new ProfileForm(),new HistoryForm(p=>{}),new PreferencesForm(()=>{}),new AppPicker(p=>{}),new LatencyForm(),new UpdateForm(),new HostsForm()};
  foreach(var form in forms)using(form){form.Show(owner);Application.DoEvents();using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,form.Size));bitmap.Save(Path.Combine(directory,form.GetType().Name+"-preview.png"));}form.Close();}
 }
 static string Normalize(string text){return text.Replace("\r\n","\n").TrimEnd();}
 public static async Task<int> Run(string[] args){string report=args.Length>0?args[0]:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests","report.txt");string reference=args.Length>1?args[1]:"";bool live=args.Contains("--live");Directory.CreateDirectory(Path.GetDirectoryName(report));lines.Add("Zapret 2 native 3.2 — "+DateTime.Now.ToString("o"));var token=CancellationToken.None;var settings=Core.Load();string original=File.ReadAllText(Core.PathOf("manager-base.txt"));
  try{
   WindowPlacementRegression(Check);
  PackageServiceDiagnosticRegression(Check);
   UpdateErrorRegression(Check);
   await InstallTransactionRegression(Check);
   await IPSetUpdateRegression(Check);
   FlowsealAlt14Regression(Check);
   FlowsealAlt4Regression(Check);
   UdpTuningRegression(Check);
   await QuickUdpRegression(Check);
   Check(MainForm.ServiceActionText("Running")=="Выключить zapret"&&MainForm.ServiceActionText("Stopped")=="Включить zapret"&&MainForm.ServiceActionText("NotInstalled")=="Установить службу","home service action follows running, stopped and missing states");
   var unknownSettings=Core.Json.Deserialize<Settings>("{\"Game\":\"udp\",\"IPSet\":\"loaded\",\"FutureOption\":true}");
   string migratedConfig=Core.Build(unknownSettings);
   Check(Normalize(migratedConfig)==Normalize(Core.Build(new Settings {Game="udp",IPSet="loaded"})),"unknown settings are ignored without changing supported profiles");
   Check(!Core.Json.Serialize(unknownSettings).Contains("FutureOption"),"unknown settings are not persisted");
   var unavailableFake=Core.Json.Deserialize<Settings>("{\"GameFake\":\"missing-legacy-file.bin\"}");
   Core.Build(unavailableFake);
   Check(unavailableFake.GameFake=="ACTIVE_GAME_UDP.bin","unavailable custom UDP fake falls back to the standard game fake");
   foreach(string game in new[]{"off","udp","tcp","all"})foreach(string ip in new[]{"none","loaded","any"}){var s=Core.Read<Settings>(Core.PathOf("manager-settings.json"));s.Game=game;s.IPSet=ip;string text=Core.Build(s);await Core.Validate(text,token);Check(true,"winws2 accepts "+game+"/"+ip);if(reference!="")Check(Normalize(text)==Normalize(File.ReadAllText(Path.Combine(reference,game+"-"+ip+".txt"))),"configuration matches PowerShell "+game+"/"+ip);}
   foreach(var c in Network.Candidates()){string b=Network.TuneBase(original,c);await Core.Validate(Core.Build(settings,b),token);Check(true,"candidate dry-run "+c.Id);if(reference!="")Check(Normalize(b)==Normalize(File.ReadAllText(Path.Combine(reference,c.Id+".base"))),"strategy matches PowerShell "+c.Id);}
   var ordinary=Core.Load();ordinary.YouTubeWs=false;string ordinaryConfig=Core.Build(ordinary);Check(!ordinaryConfig.Contains("wssize")&&!ordinaryConfig.Contains("ipcache-hostname=1"),"YouTube WS is off by default and adds no packet-processing rules");
   foreach(string mode in new[]{"ws-disorder","ws-disorder2","ws-fake"}){var ws=Core.Load();ws.YouTubeWs=true;ws.YouTubeWsMode=mode;string wsConfig=Core.Build(ws);Check(wsConfig.Contains("--ipcache-hostname=1")&&wsConfig.Contains("--hostlist-domains=googlevideo.com")&&wsConfig.Contains("--lua-desync=wssize_first_retry")&&wsConfig.Contains("--lua-desync=wssize_compensate")&&wsConfig.Contains("--lua-desync=wssize:wsize=1:scale=1"),"YouTube WS "+mode+" builds an isolated retry/compensation profile");if(mode=="ws-disorder2")Check(wsConfig.Contains("sld+2,midsld+2,endhost-3"),"YouTube WS disorder2 uses its distinct split positions");if(mode=="ws-fake")Check(wsConfig.Contains("--blob=gz:0x00000000")&&wsConfig.Contains("tcp_ack=-66000"),"YouTube WS fake mode includes its inline fake blob");await Core.Validate(wsConfig,token);Check(true,"winws2 accepts YouTube WS mode "+mode);}
   var standardVoice=Core.Load();string standardVoiceConfig=Core.Build(standardVoice);Check(!standardVoiceConfig.Contains("quic_google2")&&!standardVoiceConfig.Contains("udplen:increment=32"),"standard Discord voice profile remains unchanged by default");
   var savedVoice=Core.Json.Deserialize<Settings>(Core.Json.Serialize(new Settings {DiscordVoiceMode="flowseal-exp"}));Check(savedVoice.DiscordVoiceMode=="flowseal-exp"&&Core.Json.Deserialize<Settings>("{\"Game\":\"off\"}").DiscordVoiceMode=="standard","Discord voice selection persists and older settings default to standard");
   Check(MainForm.DiscordVoiceLabel("flowseal-exp")=="EXP (Flowseal 2.0.0)"&&MainForm.DiscordVoiceId("EXP (Flowseal 2.0.0)")=="flowseal-exp"&&MainForm.DiscordVoiceId("Стандартный")=="standard","Discord voice setting round-trips between the selector and saved profile");
   var expVoice=Core.Load();expVoice.DiscordVoiceMode="flowseal-exp";string expVoiceConfig=Core.Build(expVoice);Check(expVoiceConfig.Contains("--out-range=a --payload=discord_ip_discovery,stun")&&expVoiceConfig.Contains("--payload=unknown")&&expVoiceConfig.Contains("--lua-desync=fake:blob=quic_google2:repeats=6")&&expVoiceConfig.Contains("--lua-desync=fake:blob=quic_google3:repeats=1")&&expVoiceConfig.Contains("--lua-desync=udplen:increment=32:min=1200:max=1300")&&!expVoiceConfig.Contains("--filter-l7=stun,discord \r\n"),"experimental Discord voice profile replaces old handling with Flowseal 2.0.0 parameters");await Core.Validate(expVoiceConfig,token);Check(true,"winws2 accepts experimental Discord voice profile");
   var invalidVoice=Core.Load();invalidVoice.DiscordVoiceMode="unknown";bool invalidVoiceRejected=false;try{Core.Build(invalidVoice);}catch(ArgumentException){invalidVoiceRejected=true;}Check(invalidVoiceRejected,"unknown Discord voice modes are rejected before applying config");
   var legacyWs=Core.Json.Deserialize<Settings>("{\"YouTubeWs\":true}");Check(Core.Build(legacyWs).Contains("--lua-desync=wssize_first_retry"),"existing enabled YouTube WS preference migrates to the default mode");var invalidWs=Core.Load();invalidWs.YouTubeWs=true;invalidWs.YouTubeWsMode="unknown";bool invalidWsRejected=false;try{Core.Build(invalidWs);}catch(ArgumentException){invalidWsRejected=true;}Check(invalidWsRejected,"unknown YouTube WS modes are rejected before applying config");
   Check(Core.ValidateIPSet("# comment\n1.2.3.4/24\n2001:db8::/32")==2,"IPv4/IPv6 validator");bool rejected=false;try{Core.ValidateIPSet("1.2.3.4/33");}catch{rejected=true;}Check(rejected,"invalid CIDR rejected");
   string hosts=Core.MergeHosts("127.0.0.1 localhost\r\n1.2.3.4 old.example keep.example\r\n","8.8.8.8 old.example");Check(hosts.Contains("127.0.0.1 localhost")&&hosts.Contains("1.2.3.4 keep.example")&&hosts.Contains("8.8.8.8 old.example"),"Hosts preserves unrelated mappings");
   await MockStun();await RelayTest();
   var good=new Measurement();good.Samples.Add(new Sample {Core=true,Success=true,Seconds=.4,Target="HTTP"});var bad=new Measurement();bad.Samples.Add(new Sample {Core=true,Success=false,Seconds=.01,Target="HTTP"});Check(Network.Winner(new[]{new Candidate {Id="current",Measurement=good},new Candidate {Id="split",Measurement=bad}}).Id=="current","failed mandatory probe cannot win");var uncertain=new Measurement();uncertain.Samples.AddRange(good.Samples);uncertain.Samples.Add(new Sample {Target="Discord media voice",Unknown=true});Check(uncertain.Valid&&uncertain.Media==0,"unknown media is not success");uncertain.Samples.Add(new Sample {Target="Discord media screen",Success=false});Check(!uncertain.Valid,"media failure excludes candidate");
   var intermittent=new Measurement();intermittent.Samples.AddRange(new[]{new Sample {Target="service",Core=true,Success=true},new Sample {Target="service",Core=true,Success=false},new Sample {Target="service",Core=true,Success=true}});Check(intermittent.Valid,"mandatory endpoint accepts majority of repeated probes");intermittent.Samples[2].Success=false;Check(!intermittent.Valid,"mandatory endpoint rejects minority successes");
   var before=Process.GetProcessesByName("curl").Select(p=>p.Id).ToArray();using(var stop=new CancellationTokenSource()){stop.CancelAfter(100);bool cancelled=false;try{await Core.Run(Path.Combine(Environment.SystemDirectory,"curl.exe"),"--noproxy \"*\" --max-time 30 http://192.0.2.1:81",stop.Token,32000);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"cancellation interrupts subprocess");}Check(!Process.GetProcessesByName("curl").Any(p=>!before.Contains(p.Id)),"cancelled curl process cleaned up");
   if(args.Contains("--updates")){var ipset=await Core.Fetch("https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/ipset-service.txt");Check(Core.ValidateIPSet(ipset)>0,"real IPSet update downloads and validates");var hostsUpdate=await Core.Fetch("https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/hosts");Check(Core.MergeHosts("127.0.0.1 localhost",hostsUpdate).Contains("127.0.0.1 localhost"),"real Hosts update downloads, validates, merges; system Hosts untouched");lines.Add("UPDATE: "+await Core.Updates());Check(true,"official winws2 update API reachable");}
   if(args.Contains("--integration"))await Integration(token);
   if(live){var snap=Core.Backup();var liveResults=new List<Candidate>();try{Core.Guard();foreach(var c in Network.Candidates()){lines.Add("RUN: "+c.Id);File.WriteAllLines(report,lines,Encoding.UTF8);await Core.Apply(settings,token,Network.TuneBase(original,c));if(Core.State()!="Running")Core.Control("On");await Task.Delay(700);c.Measurement=await Network.Measure(2,token);liveResults.Add(c);lines.Add("NETWORK: "+c.Id+" "+c.Measurement.Good+"/"+c.Measurement.Samples.Count+" P90="+c.Measurement.P90.ToString("0.000"));foreach(var p in c.Measurement.Samples)if(!p.Success)lines.Add("DETAIL: "+p.Target+" "+p.Error);}
    Core.Write(Path.Combine(Path.GetDirectoryName(report),"strategies.json"),liveResults);Check(Network.Winner(liveResults)!=null,"at least one strategy passes mandatory live checks");
   }finally{Core.Restore(snap);}Check(Core.State()==snap.State&&new[]{"manager-base.txt","config.txt","manager-settings.json"}.All(f=>File.ReadAllBytes(Core.PathOf(f)).SequenceEqual(File.ReadAllBytes(Path.Combine(snap.Directory,f)))),"all strategies tested; exact restoration of settings/config/service state");
   }
  }catch(Exception e){Check(false,e.ToString());}lines.Add("Failures: "+failures);File.WriteAllLines(report,lines,Encoding.UTF8);return failures==0?0:1;
 }
 static void WindowPlacementRegression(Action<bool,string> check){
  var primary=new Rectangle(0,0,1920,1080);var secondary=new Rectangle(1920,0,1280,1024);var saved=new Rectangle(2050,90,1100,820);var fallback=new Rectangle(410,130,1100,820);
  check(WindowPlacement.Restore(saved,fallback,new[]{primary,secondary},new Size(960,700))==saved,"window geometry restores on a connected secondary monitor");
  var offscreen=new Rectangle(-3000,-1800,1100,820);var returned=WindowPlacement.Restore(offscreen,fallback,new[]{primary,secondary},new Size(960,700));check(returned.Left>=primary.Left&&returned.Top>=primary.Top&&returned.Right<=primary.Right&&returned.Bottom<=primary.Bottom,"off-screen window returns fully into the primary work area");
  var invalid=WindowPlacement.Restore(new Rectangle(0,0,320,200),fallback,new[]{primary},new Size(960,700));check(invalid==fallback,"invalid saved window size uses the default bounds");
  var prefs=Core.Json.Deserialize<UiPreferences>(Core.Json.Serialize(new UiPreferences {WindowX=saved.X,WindowY=saved.Y,WindowWidth=saved.Width,WindowHeight=saved.Height,WindowMaximized=true}));check(prefs.WindowX==saved.X&&prefs.WindowY==saved.Y&&prefs.WindowWidth==saved.Width&&prefs.WindowHeight==saved.Height&&prefs.WindowMaximized,"window placement and maximized state persist in UI preferences");
  var captured=WindowPlacement.Capture(new UiPreferences(),saved,false);bool normalStateSaved=!captured.WindowMaximized;var maximized=WindowPlacement.Capture(captured,Rectangle.Empty,true);check(captured.WindowX==saved.X&&captured.WindowY==saved.Y&&captured.WindowWidth==saved.Width&&captured.WindowHeight==saved.Height&&normalStateSaved&&maximized.WindowMaximized&&maximized.WindowWidth==saved.Width,"normal bounds are saved and maximized state preserves them");
  var updated=WindowPlacement.Preserve(new UiPreferences {StartInTray=true},new UiPreferences {WindowX=saved.X,WindowY=saved.Y,WindowWidth=saved.Width,WindowHeight=saved.Height,WindowMaximized=true});check(updated.StartInTray&&updated.WindowX==saved.X&&updated.WindowY==saved.Y&&updated.WindowWidth==saved.Width&&updated.WindowHeight==saved.Height&&updated.WindowMaximized,"launch preference updates preserve saved window geometry");
  var oldPreferences=Core.Json.Deserialize<UiPreferences>("{\"StartInTray\":true}");check(oldPreferences.StartInTray&&oldPreferences.WindowWidth==0&&!oldPreferences.WindowMaximized,"existing tray preferences remain valid without window geometry");
 }
 static void PackageServiceDiagnosticRegression(Action<bool,string> check){string stage=Package.ServiceTestLine("START_SERVICE","Stopped","timeout");check(stage.Contains("STAGE=START_SERVICE")&&stage.Contains("STATE=Stopped")&&stage.Contains("DETAIL=timeout"),"package service smoke test diagnostics record the failing stage, service state, and detail");}
 static void UpdateErrorRegression(Action<bool,string> check){
  string timeout=UpdateForm.ExplainCheckFailure(new TaskCanceledException());check(timeout.Contains("GitHub")&&timeout.Contains("ожидания"),"release check explains a GitHub timeout");
  var dns=new HttpRequestException("request failed",new WebException("dns failed",WebExceptionStatus.NameResolutionFailure));string dnsText=UpdateForm.ExplainCheckFailure(dns);check(dnsText.Contains("DNS")&&dnsText.Contains("GitHub"),"release check identifies DNS resolution failures");
  string socketDns=UpdateForm.ExplainCheckFailure(new HttpRequestException("request failed",new SocketException((int)SocketError.HostNotFound)));check(socketDns.Contains("DNS")&&socketDns.Contains("GitHub"),"release check identifies socket DNS failures");
  string tls=UpdateForm.ExplainCheckFailure(new WebException("certificate rejected",WebExceptionStatus.TrustFailure));check(tls.Contains("TLS")&&tls.Contains("GitHub"),"release check identifies TLS certificate failures");
  string authTls=UpdateForm.ExplainCheckFailure(new HttpRequestException("request failed",new System.Security.Authentication.AuthenticationException("handshake failed")));check(authTls.Contains("TLS")&&authTls.Contains("GitHub"),"release check identifies TLS handshake failures");
 }
 static async Task InstallTransactionRegression(Action<bool,string> check){
  var steps=new List<string>();
  await Core.InstallServiceTransaction(()=>{steps.Add("create");return Task.CompletedTask;},()=>{steps.Add("start");return Task.CompletedTask;},()=>{steps.Add("rollback");return Task.CompletedTask;});
  check(string.Join(",",steps)=="create,start","successful service install keeps created service");
  steps.Clear();bool failed=false;
  try{await Core.InstallServiceTransaction(()=>{steps.Add("create");return Task.CompletedTask;},()=>{steps.Add("start");throw new InvalidOperationException("simulated startup failure");},()=>{steps.Add("rollback");return Task.CompletedTask;});}catch(InvalidOperationException e){failed=e.Message=="simulated startup failure";}
  check(failed&&string.Join(",",steps)=="create,start,rollback","failed service start rolls back new service and preserves cause");
  string config=Path.Combine(Path.GetTempPath(),"zaper-install-transaction-"+Guid.NewGuid().ToString("N")+".txt");byte[] original=Encoding.ASCII.GetBytes("previous configuration\r\n");File.WriteAllBytes(config,original);
  try{await Core.InstallServiceTransaction(()=>Task.CompletedTask,()=>{File.WriteAllText(config,"partial new configuration");throw new InvalidOperationException("write/start failure");},()=>{Core.RestoreInstallConfig(config,original);return Task.CompletedTask;});}catch(InvalidOperationException){}
  check(File.ReadAllBytes(config).SequenceEqual(original),"failed install restores exact previous configuration");File.Delete(config);
  config=Path.Combine(Path.GetTempPath(),"zaper-install-transaction-"+Guid.NewGuid().ToString("N")+".txt");Core.RestoreInstallConfig(config,null);check(!File.Exists(config),"rollback removes config created by failed first install");
  steps.Clear();failed=false;
  try{await Core.InstallServiceTransaction(()=>{steps.Add("create");throw new InvalidOperationException("simulated create failure");},()=>{steps.Add("start");return Task.CompletedTask;},()=>{steps.Add("rollback");return Task.CompletedTask;});}catch(InvalidOperationException){failed=true;}
  check(failed&&string.Join(",",steps)=="create","failed service creation does not run cleanup for a service that was not created");
 }
 static async Task IPSetUpdateRegression(Action<bool,string> check){
  string previous=Core.Root;string root=Path.Combine(Path.GetTempPath(),"zaper-ipset-update-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(Path.Combine(root,"lists"));Core.Root=root;
  string path=Core.PathOf("lists\\ipset-all.txt");byte[] original=Encoding.ASCII.GetBytes("192.0.2.0/24\r\n");File.WriteAllBytes(path,original);
  try{
   bool invalid=false;try{await Core.ReplaceIPSet("not-an-ip\n",CancellationToken.None,()=>Task.CompletedTask);}catch{invalid=true;}
   check(invalid&&File.ReadAllBytes(path).SequenceEqual(original),"invalid IPSet update is rejected before replacing the current list");
   bool failed=false;try{await Core.ReplaceIPSet("198.51.100.0/24\n",CancellationToken.None,()=>Task.FromException(new InvalidOperationException("simulated apply failure")));}catch(InvalidOperationException e){failed=e.Message=="simulated apply failure";}
   check(failed&&File.ReadAllBytes(path).SequenceEqual(original),"failed IPSet application restores the exact previous list");
   string result=await Core.ReplaceIPSet("198.51.100.0/24\n203.0.113.0/24\n",CancellationToken.None,()=>Task.CompletedTask);
   check(result=="IPSet обновлён: 2"&&File.ReadAllText(path)=="198.51.100.0/24\n203.0.113.0/24\n","validated IPSet update is committed after successful application");
  }finally{Core.Root=previous;Directory.Delete(root,true);}
 }
 static void FlowsealAlt14Regression(Action<bool,string> check){
  var candidate=Network.Find("flowseal-2.0-alt14");
  check(candidate!=null&&candidate.Name.Contains("ALT14"),"Flowseal 2.0 ALT14 strategy is available to manual selection and auto-tuning");
  if(candidate==null)return;
  string basis="--wf-tcp-out=443\r\n--new\r\n--filter-l7=tls\r\n--payload=tls_client_hello\r\n--lua-desync=old\r\n--new\r\n--filter-l7=tls\r\n--payload=tls_client_hello\r\n--lua-desync=old\r\n";
  string tuned=Network.TuneBase(basis,candidate);
  check(tuned.Contains("tcp_ack=-66000")&&tuned.Contains("tcp_seq=-10000")&&tuned.Contains("sld+2,midsld+2,endhost-3"),"ALT14 applies the current sequence/acknowledgment and disorder parameters to TLS profiles");
 }
 static void FlowsealAlt4Regression(Action<bool,string> check){
  var candidate=Network.Find("flowseal-2.0-fake-auto-alt4");
  check(candidate!=null&&candidate.Name.Contains("ALT4"),"Flowseal 2.0 FAKE TLS AUTO ALT4 adaptation is available to manual selection and auto-tuning");
  if(candidate==null)return;
  string basis="--wf-tcp-out=443\r\n--new\r\n--filter-l7=tls\r\n--payload=tls_client_hello\r\n--lua-desync=old\r\n--new\r\n--filter-l7=tls\r\n--payload=tls_client_hello\r\n--lua-desync=old\r\n";
  string tuned=Network.TuneBase(basis,candidate);
  check(tuned.Contains("seqovl=600")&&tuned.Contains("pos=sld,sld+3,endhost-1")&&tuned.Contains("tcp_ack=-66000")&&tuned.Contains("seqovl_pattern=tls_google")&&tuned.Contains("--blob=zero4:0x00000000"),"ALT4 applies its split positions and ACK behavior using local inline/available TLS blobs");
 }
 static void UdpTuningRegression(Action<bool,string> check){
  var udp2=Network.Find("udp-2");var udp6=Network.Find("udp-6");
  string basis="--new\r\n--lua-desync=fake:blob=quic_google:repeats=4\r\n--lua-desync=fake:blob=discord_udp:repeats=4:payload=all\r\n--new\r\n--filter-udp=1024-65535\r\n--lua-desync=fake:blob=game_udp:repeats=5:payload=all\r\n";
  string tuned2=Network.TuneBase(basis,udp2);string tuned6=Network.TuneBase(basis,udp6);
  check(tuned2.Contains("blob=game_udp:repeats=2:payload=all")&&tuned6.Contains("blob=game_udp:repeats=6:payload=all"),"UDP repeat candidates also tune the game UDP profile while preserving payload scope");
  check(tuned2.Contains("blob=quic_google:repeats=2")&&tuned2.Contains("blob=discord_udp:repeats=2:payload=all")&&tuned6.Contains("blob=discord_udp:repeats=6:payload=all"),"UDP repeat candidates keep QUIC and Discord UDP settings aligned");
 }
 static async Task QuickUdpRegression(Action<bool,string> check){
  var web=new Sample {Target="Discord Gateway",Core=true,Success=true,Seconds=.2};
  Func<CancellationToken,Task<Sample[]>> webProbe=token=>Task.FromResult(new[]{web});
  var udpGood=new Sample {Target="UDP STUN direct: fixture",Success=true,Seconds=.03};
  var udpBad=new Sample {Target="UDP STUN direct: fixture",Success=false,Seconds=2.2};
  var withUdp=await Network.MeasureQuick(CancellationToken.None,webProbe,token=>Task.FromResult(udpGood));
  var withoutUdp=await Network.MeasureQuick(CancellationToken.None,webProbe,token=>Task.FromResult(udpBad));
  check(withUdp.Samples.Any(s=>s.Target.StartsWith("UDP STUN")&&s.Success&&!s.Core),"quick strategy measurement records UDP STUN without making it mandatory");
  check(Network.QuickUdpTimeoutMs==1500,"quick UDP probe has a bounded timeout to keep auto-tuning responsive");
  var winner=Network.Winner(new[]{new Candidate {Id="udp-response",Measurement=withUdp},new Candidate {Id="web-only",Measurement=withoutUdp}});
  check(winner!=null&&winner.Id=="udp-response","successful quick UDP response affects strategy ranking");
 }
 public static async Task<int> RunQuickUdpTest(string report){var results=new List<string>();int failures=0;await QuickUdpRegression((ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;});results.Add("Failures: "+failures);Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;}
 public static int RunFlowsealStrategyRegression(string report){var results=new List<string>();int failures=0;Action<bool,string> check=(ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};FlowsealAlt14Regression(check);FlowsealAlt4Regression(check);UdpTuningRegression(check);results.Add("Failures: "+failures);Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;}
 public static async Task<int> RunInstallTransactionTest(string report){var results=new List<string>();int failures=0;await InstallTransactionRegression((ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;});results.Add("Failures: "+failures);Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;}
 public static int RunAboutConsolidationTest(string report){var results=new List<string>();int failures=0;Action<bool,string> check=(ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};check(Type.GetType("ZapretManager.AboutForm")==null,"standalone About window is removed");using(var update=new UpdateForm()){var controls=Walk(update).ToArray();check(controls.OfType<LinkLabel>().Any(l=>l.Name=="sourceCode"&&l.Text.Contains("GitHub")),"source-code link is available in the existing update window");var details=controls.OfType<TextBox>().FirstOrDefault(t=>t.Text.Contains("MIT License"));check(details!=null&&details.Text.IndexOf("лицензии сторонних компонентов",StringComparison.OrdinalIgnoreCase)>=0,"version and license information stay available with update details");check(details!=null&&details.Text.Contains("Проверьте последний релиз")&&details.Text.Contains("SHA-256")&&details.Text.Contains("Другие действия")&&!details.Text.Contains("можно скачать через GitHub в браузере"),"update instructions describe built-in release checking, verified download, and secondary actions");var buttons=controls.OfType<Button>().ToArray();var more=buttons.FirstOrDefault(b=>b.Name=="otherActions");check(buttons.Length==3&&more!=null,"update window keeps only the two primary actions and one secondary menu");var menu=more==null?null:more.ContextMenuStrip;check(menu!=null&&menu.Items.Cast<ToolStripItem>().Any(i=>i.Name=="openReleases")&&menu.Items.Cast<ToolStripItem>().Any(i=>i.Name=="installLocal"),"secondary update actions remain available in the menu");}results.Add("Failures: "+failures);Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;}
 public static int RunUpdateChannelTest(string report){var results=new List<string>();int failures=0;Action<bool,string> check=(ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};
  Func<string,bool,Dictionary<string,object>> fixture=(tag,pre)=>{var asset=new Dictionary<string,object>{{"name","Zapret2Manager-Setup-"+tag.Substring(1)+"-x64.exe"},{"digest","sha256:"+new string('a',64)}};return new Dictionary<string,object>{{"tag_name",tag},{"draft",false},{"prerelease",pre},{"body","fixture"},{"assets",new object[]{asset}}};};
  var releases=new[]{fixture("v3.8.30",false),fixture("v3.8.31-canary.2",true),fixture("v3.8.31-beta.1",true)};
  check(UpdateForm.ChannelOf("v3.8.30")=="release"&&UpdateForm.ChannelOf("v3.8.31-beta.1")=="beta"&&UpdateForm.ChannelOf("v3.8.31-canary.2")=="canary","release tags map to their explicit channel");
  check(UpdateForm.SelectRelease(releases,"release")["tag_name"].ToString()=="v3.8.30","stable selection excludes newer prerelease tags");
  check(UpdateForm.SelectRelease(releases,"beta")["tag_name"].ToString()=="v3.8.31-beta.1"&&UpdateForm.SelectRelease(releases,"canary")["tag_name"].ToString()=="v3.8.31-canary.2","beta and canary select only matching tags");
  bool invalid=false;try{UpdateForm.SelectRelease(releases,"nightly");}catch(ArgumentException){invalid=true;}check(invalid&&UpdateForm.ChannelOf("v3.8.31-preview.1")==null,"unknown channels and tag forms are rejected");
  var wrong=fixture("v3.8.32-beta.1",false);bool mismatch=false;try{UpdateForm.SelectRelease(new[]{wrong},"beta");}catch(InvalidOperationException){mismatch=true;}check(mismatch,"release metadata prerelease flag must match the channel");
  results.Add("Failures: "+failures);Directory.CreateDirectory(Path.GetDirectoryName(report));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;
 }
 static async Task Integration(CancellationToken token){var snap=Core.Backup();try{Core.Guard();Core.Control("Off");Check(Core.State()=="Stopped","native stop service");Core.Service="zapret2-native-test";try{await Core.Install(token);Check(Core.State()=="Running","native SCM create/start test service");Core.Control("Restart");Check(Core.State()=="Running","native service restart");await Core.Remove(token);Check(Core.State()=="NotInstalled","native test service remove");}finally{if(Core.State()!="NotInstalled")Core.Remove(token).GetAwaiter().GetResult();Core.Service="zapret2";}}finally{Core.Service="zapret2";Core.Restore(snap);}Check(Core.State()==snap.State,"original service restored after install/remove tests");
  using(var cts=new CancellationTokenSource()){bool cancelled=false;try{await Network.Tune(cts.Token,(p,m)=>cts.CancelAfter(100));}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"autotuner cancellation completes without mutex ownership error");}Check(!File.Exists(Core.PathOf("autotune-pending.json"))&&Core.State()==snap.State&&new[]{"manager-base.txt","config.txt","manager-settings.json"}.All(f=>File.ReadAllBytes(Core.PathOf(f)).SequenceEqual(File.ReadAllBytes(Path.Combine(snap.Directory,f)))),"autotuner cancellation restores exact configuration/state");Check(!Core.Context().Contains("Radmin"),"unused Radmin adapter is not reported as Internet VPN");
  string originalProxy=Core.Proxy();if(originalProxy=="127.0.0.1:10809"){try{await Relay.On(17,token);Check(Core.Proxy()=="127.0.0.1:10819","native relay activation");var s=await Network.Http("Discord proxy","https://discord.com/api/v10/gateway","gateway",true,token,Core.Proxy());Check(s.Success,"Discord TLS passes through native relay");var live=Core.Read<RelayLive>(Core.PathOf("vpn-upload-live.json"));using(var p=Process.GetProcessById(live.PID)){p.Kill();p.WaitForExit(4000);}for(int n=0;n<50&&Core.Proxy()=="127.0.0.1:10819";n++)await Task.Delay(100);Check(Core.Proxy()==originalProxy,"native watchdog restores proxy after relay crash");}finally{Relay.Off();}}else lines.Add("SKIP: real relay integration requires Happ proxy 10809; local relay test passed");
 }
 static async Task MockStun(){using(var server=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){int port=((IPEndPoint)server.Client.LocalEndPoint).Port;var respond=Task.Run(async()=>{var request=await server.ReceiveAsync();byte[] a=(byte[])request.Buffer.Clone();a[0]=1;a[1]=1;await server.SendAsync(a,a.Length,request.RemoteEndPoint);});var probe=await Network.Stun("127.0.0.1",port,CancellationToken.None);await respond;Check(probe.Success,"STUN validates correct cookie/transaction");}using(var server=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){int port=((IPEndPoint)server.Client.LocalEndPoint).Port;var respond=Task.Run(async()=>{var request=await server.ReceiveAsync();byte[] a=(byte[])request.Buffer.Clone();a[0]=1;a[1]=1;a[8]^=1;await server.SendAsync(a,a.Length,request.RemoteEndPoint);});var probe=await Network.Stun("127.0.0.1",port,CancellationToken.None);await respond;Check(!probe.Success,"STUN rejects mismatched transaction");}}
 static async Task RelayTest(){var upstream=new TcpListener(IPAddress.Loopback,0);upstream.Start();int up=((IPEndPoint)upstream.LocalEndpoint).Port;var reserve=new TcpListener(IPAddress.Loopback,0);reserve.Start();int port=((IPEndPoint)reserve.LocalEndpoint).Port;reserve.Stop();int length=2*1024*1024;var sink=Task.Run(async()=>{using(var peer=await upstream.AcceptTcpClientAsync()){var stream=peer.GetStream();var b=new byte[8192];int got=0;while(got<length){int n=await stream.ReadAsync(b,0,b.Length);if(n==0)break;got+=n;}await stream.WriteAsync(new byte[]{42},0,1);return got;}});try{using(var relay=new UploadRelay(port,8,up))using(var client=new TcpClient()){await client.ConnectAsync(IPAddress.Loopback,port);var sw=Stopwatch.StartNew();byte[] b=new byte[length];await client.GetStream().WriteAsync(b,0,b.Length);byte[] reply=new byte[1];var read=client.GetStream().ReadAsync(reply,0,1);if(await Task.WhenAny(read,Task.Delay(10000))!=read)throw new TimeoutException("relay test");Check(await read==1&&reply[0]==42&&await sink==length,"relay forwards both directions without corruption");Check(sw.Elapsed.TotalSeconds>1.7&&sw.Elapsed.TotalSeconds<5,"relay enforces aggregate upload limit");}}finally{upstream.Stop();}}
}
}
