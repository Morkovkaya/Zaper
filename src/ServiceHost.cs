using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Net.NetworkInformation;
namespace ZapretManager {
public class EngineHealth {public int PID;public bool Ready,TcpStatsAvailable;public string Error="",Updated,StartedUtc;public long UptimeSeconds,CpuMilliseconds,WorkingSetBytes,PrivateBytes;public int HandleCount,ThreadCount,TcpConnections,TcpEstablished,TcpSynSent,TcpTimeWait,TcpCloseWait,TcpOther;
 public static EngineHealth Snapshot(Process process,DateTime startedUtc,DateTime updatedUtc,bool ready,string error){if(process==null)throw new ArgumentNullException("process");process.Refresh();DateTime start=startedUtc.ToUniversalTime(),now=updatedUtc.ToUniversalTime();var health=new EngineHealth {PID=process.Id,Ready=ready,Error=error??"",Updated=now.ToString("o"),StartedUtc=start.ToString("o"),UptimeSeconds=Math.Max(0,(long)(now-start).TotalSeconds),CpuMilliseconds=Math.Max(0,(long)process.TotalProcessorTime.TotalMilliseconds),WorkingSetBytes=process.WorkingSet64,PrivateBytes=process.PrivateMemorySize64,HandleCount=process.HandleCount,ThreadCount=process.Threads.Count};try{var connections=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();health.TcpConnections=connections.Length;foreach(var connection in connections)switch(connection.State){case TcpState.Established:health.TcpEstablished++;break;case TcpState.SynSent:health.TcpSynSent++;break;case TcpState.TimeWait:health.TcpTimeWait++;break;case TcpState.CloseWait:health.TcpCloseWait++;break;default:health.TcpOther++;break;}health.TcpStatsAvailable=true;}catch{}return health;}
 public static string FormatLogLine(EngineHealth health){if(health==null)throw new ArgumentNullException("health");return String.Format(System.Globalization.CultureInfo.InvariantCulture,"HEALTH pid={0} startedUtc={1} uptime={2:0.00}h cpuMs={3} workingSet={4} privateBytes={5} handles={6} threads={7} systemTcpAvailable={8} systemTcp={9} established={10} synSent={11} timeWait={12} closeWait={13} other={14}",health.PID,health.StartedUtc??"",health.UptimeSeconds/3600.0,health.CpuMilliseconds,health.WorkingSetBytes,health.PrivateBytes,health.HandleCount,health.ThreadCount,health.TcpStatsAvailable,health.TcpConnections,health.TcpEstablished,health.TcpSynSent,health.TcpTimeWait,health.TcpCloseWait,health.TcpOther);}
}
public sealed class EngineService:ServiceBase {
 const int HealthIntervalMilliseconds=15*60*1000;Process engine;IntPtr job;Timer healthTimer;DateTime engineStartedUtc;readonly object logLock=new object();int publishingHealth;
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateJobObject(IntPtr attributes,string name);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr job,int type,IntPtr data,int size);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
 public EngineService(string name){ServiceName=name;CanStop=true;CanShutdown=true;}
 string StatusFile{get{return Core.PathOf(ServiceName+"-engine-status.json");}}
 void Status(bool ready,string error){var process=engine;EngineHealth health=process!=null&&!process.HasExited?EngineHealth.Snapshot(process,engineStartedUtc,DateTime.UtcNow,ready,error):new EngineHealth {PID=process==null?0:process.Id,Ready=ready,Error=error??"",Updated=DateTime.UtcNow.ToString("o")};Core.Write(StatusFile,health);}
 void Log(string text){if(text==null)return;lock(logLock){try{File.AppendAllText(Core.PathOf("engine-service.log"),DateTime.Now.ToString("o")+" "+text+Environment.NewLine);}catch{}}}
  void PublishRuntimeHealth(){if(Interlocked.Exchange(ref publishingHealth,1)!=0)return;try{var process=engine;if(process==null||process.HasExited)return;var health=EngineHealth.Snapshot(process,engineStartedUtc,DateTime.UtcNow,true,"");Core.Write(StatusFile,health);Log(EngineHealth.FormatLogLine(health));}catch(Exception e){Log("HEALTH snapshot failed: "+e.Message);}finally{Interlocked.Exchange(ref publishingHealth,0);}}
 void StopHealthTimer(){var timer=healthTimer;healthTimer=null;if(timer!=null)using(var done=new ManualResetEvent(false)){if(timer.Dispose(done))done.WaitOne();}}
 internal static bool ShouldRetryStartup(int attempt,int exitCode){return attempt==0&&exitCode==unchecked((int)0xC0000142);}
 protected override void OnStart(string[] args){RequestAdditionalTime(60000);try{
  Core.Preflight();string text=File.ReadAllText(Core.PathOf("config.txt"));
  job=CreateJobObject(IntPtr.Zero,null);if(job==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();IntPtr data=Marshal.AllocHGlobal(144);try{for(int n=0;n<144;n++)Marshal.WriteByte(data,n,0);Marshal.WriteInt32(data,16,0x2000);if(!SetInformationJobObject(job,9,data,144))throw new System.ComponentModel.Win32Exception();}finally{Marshal.FreeHGlobal(data);}
  ExclusionWorker.Initialize();for(int attempt=0;;attempt++){StartEngine(text);try{WaitForEngineReady();break;}catch{int exitCode=0;try{if(engine!=null&&engine.HasExited)exitCode=engine.ExitCode;}catch{}if(!ShouldRetryStartup(attempt,exitCode))throw;Log("winws2 завершился с STATUS_DLL_INIT_FAILED; повторный запуск через 500 мс");engine.Dispose();engine=null;Thread.Sleep(500);}}
  Status(true,"");healthTimer=new Timer(_=>PublishRuntimeHealth(),null,HealthIntervalMilliseconds,HealthIntervalMilliseconds);engine.EnableRaisingEvents=true;engine.Exited+=(s,e)=>{try{Status(false,"winws2 завершился (exit="+engine.ExitCode+")");ThreadPool.QueueUserWorkItem(_=>{try{Stop();}catch{}});}catch{}};
 }catch(Exception e){try{Status(false,e.Message);}catch{}Cleanup();throw;}}
 void StartEngine(string text){engine=new Process {StartInfo=new ProcessStartInfo(Core.PathOf("winws2.exe"),Regex.Replace(text,@"\r?\n"," ")){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Core.Root,RedirectStandardOutput=true,RedirectStandardError=true}};engine.OutputDataReceived+=(s,e)=>Log(e.Data);engine.ErrorDataReceived+=(s,e)=>Log(e.Data);engine.Start();engineStartedUtc=DateTime.UtcNow;if(!AssignProcessToJobObject(job,engine.Handle))throw new System.ComponentModel.Win32Exception();engine.BeginOutputReadLine();engine.BeginErrorReadLine();Status(false,"");}
 void WaitForEngineReady(){IntPtr reflect=ExclusionWorker.WinDivertOpen("processId == "+engine.Id,4,0,5);if(reflect==new IntPtr(-1))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());bool ready=false;try{using(var timeout=new Timer(s=>ExclusionWorker.WinDivertShutdown(reflect,1),null,45000,Timeout.Infinite)){byte[] packet=new byte[65575],address=new byte[80];uint length;while(ExclusionWorker.WinDivertRecv(reflect,packet,(uint)packet.Length,out length,address)){if(BitConverter.ToInt32(address,28)==0){ready=true;break;}}}}finally{ExclusionWorker.WinDivertClose(reflect);}if(!ready||engine.HasExited)throw new Exception(engine.HasExited?"winws2 завершился (exit="+engine.ExitCode+"). См. engine-service.log":"winws2 не открыл сетевой фильтр за 45 секунд. См. engine-service.log");}
 void Cleanup(){StopHealthTimer();if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}if(engine!=null){try{if(!engine.HasExited)engine.Kill();engine.WaitForExit(5000);}catch{}engine.Dispose();engine=null;}}
 protected override void OnStop(){RequestAdditionalTime(10000);if(engine!=null)engine.EnableRaisingEvents=false;Cleanup();Status(false,"");}
 protected override void OnShutdown(){OnStop();}
}
public static class ServicePaths {
 public static string Host{get{return Core.PathOf("app\\Zapret2Service.exe");}}
 public static string Executable(string image){image=Environment.ExpandEnvironmentVariables(image??"").Trim();if(image.StartsWith("\"")){int end=image.IndexOf('"',1);return end>1?image.Substring(1,end-1):"";}int split=image.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);return split>=0?image.Substring(0,split+4):"";}
 public static bool Known(string image,bool engine){string exe=Executable(image),file=Path.GetFileName(exe);return engine?string.Equals(file,"winws2.exe",StringComparison.OrdinalIgnoreCase)||string.Equals(file,"Zapret2Service.exe",StringComparison.OrdinalIgnoreCase)&&image.Contains("--engine-service"):string.Equals(file,"Zapret2Manager.exe",StringComparison.OrdinalIgnoreCase)&&image.Contains("--exclusion-service")||string.Equals(file,"Zapret2Service.exe",StringComparison.OrdinalIgnoreCase)&&image.Contains("--exclusion-service");}
 public static bool AtRoot(string image){string p=Executable(image);return p!=""&&Path.GetFullPath(p).StartsWith(Path.GetFullPath(Core.Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
}
}
