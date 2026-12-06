using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
namespace ZapretManager {
public static class Package {
 internal static string ServiceTestLine(string stage,string state,string detail){return "STAGE="+stage+" STATE="+state+(string.IsNullOrEmpty(detail)?"":" DETAIL="+detail);}
 static void ServiceTestLog(string stage,Exception error=null){string path=Core.PathOf("package-service-test.txt");string state;try{state=Core.State();}catch(Exception e){state="UNKNOWN: "+e.Message;}string detail=error==null?"":error.GetType().Name+": "+error.Message;File.AppendAllText(path,DateTime.Now.ToString("o")+" "+ServiceTestLine(stage,state,detail)+Environment.NewLine, new System.Text.UTF8Encoding(false));string health=Core.PathOf(Core.Service+"-engine-status.json");if(File.Exists(health)){try{var h=Core.Read<EngineHealth>(health);File.AppendAllText(path,"HEALTH ready="+h.Ready+" pid="+h.PID+" error="+h.Error+" updated="+h.Updated+Environment.NewLine);}catch{}}string log=Core.PathOf("engine-service.log");if(File.Exists(log)){try{string text=File.ReadAllText(log);if(text.Length>12000)text=text.Substring(text.Length-12000);File.AppendAllText(path,"ENGINE_LOG_BEGIN"+Environment.NewLine+text+Environment.NewLine+"ENGINE_LOG_END"+Environment.NewLine);}catch{}}}
 public static void Prepare(){Core.Guard();using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\zapret2")){if(k!=null&&ServicePaths.AtRoot((string)k.GetValue("ImagePath",""))){bool running=Core.State()=="Running";Core.Write(Core.PathOf("package-upgrade-state.json"),running);if(Core.State()!="Stopped")Core.Control("Off");Core.StopOrphanEngine();}}using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Exclusions.ServiceName)){if(k!=null&&ServicePaths.AtRoot((string)k.GetValue("ImagePath","")))Exclusions.Stop();}}
 public static async Task TestService(){string[] files={"manager-base.txt","config.txt","manager-settings.json"};byte[][] old=new byte[files.Length][];for(int i=0;i<files.Length;i++)old[i]=File.ReadAllBytes(Core.PathOf(files[i]));string service=Core.Service;Core.Service="zapret2-installer-test";string report=Core.PathOf("package-service-test.txt");if(File.Exists(report))File.Delete(report);ServiceTestLog("BEGIN");try{if(Core.State()!="NotInstalled")throw new Exception("Тестовая служба уже существует");File.WriteAllText(Core.PathOf("manager-base.txt"),"--wf-tcp-out=1\r\n--filter-tcp=1\r\n",System.Text.Encoding.ASCII);Core.Write(Core.PathOf("manager-settings.json"),new Settings {Game="off",IPSet="none",AutoStart=false});ServiceTestLog("INSTALL_AND_START");await Core.Install(CancellationToken.None);ServiceTestLog("RESTART");Core.Control("Restart");ServiceTestLog("REMOVE");await Core.Remove(CancellationToken.None);ServiceTestLog("PASS");}catch(Exception e){ServiceTestLog("FAILED",e);throw;}finally{try{ServiceTestLog("CLEANUP_BEGIN");if(Core.State()!="NotInstalled")awaitRemove();ServiceTestLog("CLEANUP_PASS");}catch(Exception cleanup){ServiceTestLog("CLEANUP_FAILED",cleanup);throw;}finally{Core.Service=service;for(int i=0;i<files.Length;i++)File.WriteAllBytes(Core.PathOf(files[i]),old[i]);}}}
 static void awaitRemove(){Core.Remove(CancellationToken.None).GetAwaiter().GetResult();}
 public static async Task Configure(){
  Core.Guard();
  Core.Preflight();
  string template=Core.PathOf("manager-base.template");
  if(!File.Exists(Core.PathOf("manager-base.txt")))Core.AtomicWriteText(Core.PathOf("manager-base.txt"),File.ReadAllText(template).Replace("%ROOT%",Core.Root),System.Text.Encoding.ASCII);
  if(!File.Exists(Core.PathOf("manager-settings.json")))Core.Write(Core.PathOf("manager-settings.json"),new Settings {Game="udp",IPSet="loaded",AutoStart=true});
  var settings=Core.Load();string text=Core.Build(settings);await Core.Validate(text,CancellationToken.None);
  string config=Core.PathOf("config.txt");if(File.Exists(config))File.Copy(config,Core.PathOf("config.before-3.8.14.txt"),true);
  Core.Write(Core.PathOf("manager-settings.json"),settings);
  Core.AtomicWriteText(Core.PathOf("config.txt"),text+"\r\n",System.Text.Encoding.ASCII);
  if(Array.IndexOf(Environment.GetCommandLineArgs(),"--install-service")>=0)await Core.Install(CancellationToken.None);
  string resume=Core.PathOf("package-upgrade-state.json");if(File.Exists(resume)){bool running=Core.Read<bool>(resume);if(running&&Core.State()!="NotInstalled")Core.Control("On");File.Delete(resume);}
  File.WriteAllText(Core.PathOf("package-status.txt"),"PASS: configuration verified; root="+Core.Root+"\r\n");
 }
 public static async Task Remove(){
  using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\zapret2")){if(key!=null){string image=(string)key.GetValue("ImagePath","");if(ServicePaths.AtRoot(image))await Core.Remove(CancellationToken.None);}}
  if(File.Exists(Core.PathOf("vpn-upload-state.json"))){Relay.Off();await Task.Delay(1500);}
  await Exclusions.Remove();
 }
}
}
