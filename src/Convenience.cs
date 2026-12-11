using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Drawing;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;
namespace ZapretManager {
public class UiPreferences {public bool StartInTray,PanelAutoStart;public bool NotifyErrors=true,WindowMaximized;public int WindowX,WindowY,WindowWidth,WindowHeight;}
public static class WindowPlacement {
 public static UiPreferences Preserve(UiPreferences updated,UiPreferences stored){
  if(updated==null)updated=new UiPreferences();if(stored==null)stored=new UiPreferences();
  if(updated.WindowWidth<960||updated.WindowHeight<700){updated.WindowX=stored.WindowX;updated.WindowY=stored.WindowY;updated.WindowWidth=stored.WindowWidth;updated.WindowHeight=stored.WindowHeight;updated.WindowMaximized=stored.WindowMaximized;}
  return updated;
 }
 public static UiPreferences Capture(UiPreferences preferences,Rectangle normalBounds,bool maximized){
  if(preferences==null)preferences=new UiPreferences();
  if(normalBounds.Width>0&&normalBounds.Height>0){preferences.WindowX=normalBounds.X;preferences.WindowY=normalBounds.Y;preferences.WindowWidth=normalBounds.Width;preferences.WindowHeight=normalBounds.Height;}
  preferences.WindowMaximized=maximized;return preferences;
 }
 public static Rectangle Restore(Rectangle saved,Rectangle fallback,Rectangle[] workAreas,Size minimum){
  if(saved.Width<minimum.Width||saved.Height<minimum.Height)return fallback;
  if(workAreas==null||workAreas.Length==0)return fallback;
  Rectangle selected=Rectangle.Empty;long best=0;int minVisibleWidth=Math.Min(160,Math.Max(1,minimum.Width/4)),minVisibleHeight=Math.Min(96,Math.Max(1,minimum.Height/4));
  foreach(var area in workAreas){var overlap=Rectangle.Intersect(saved,area);long visible=(long)overlap.Width*overlap.Height;if(overlap.Width>=minVisibleWidth&&overlap.Height>=minVisibleHeight&&visible>best){best=visible;selected=area;}}
  if(selected.IsEmpty){selected=workAreas[0];saved.Width=Math.Min(saved.Width,Math.Max(minimum.Width,selected.Width));saved.Height=Math.Min(saved.Height,Math.Max(minimum.Height,selected.Height));saved.X=selected.Left+(selected.Width-saved.Width)/2;saved.Y=selected.Top+(selected.Height-saved.Height)/2;return saved;}
  saved.Width=Math.Min(saved.Width,Math.Max(minimum.Width,selected.Width));saved.Height=Math.Min(saved.Height,Math.Max(minimum.Height,selected.Height));
  saved.X=selected.Width>=saved.Width?Math.Max(selected.Left,Math.Min(saved.X,selected.Right-saved.Width)):selected.Left;
  saved.Y=selected.Height>=saved.Height?Math.Max(selected.Top,Math.Min(saved.Y,selected.Bottom-saved.Height)):selected.Top;
  return saved;
 }
}
public class SavedProfile {public string Name;public Settings Settings;public string[] Applications;public bool ExclusionsEnabled;}
internal sealed class DiagnosticLogSelection {public string[] Tail,Health;}
internal static class DiagnosticLogReader {
 internal const int HealthSnapshotLimit=7*24*60*60/(5*60);
 public static DiagnosticLogSelection Select(TextReader reader){if(reader==null)throw new ArgumentNullException("reader");var tail=new Queue<string>(300);var health=new Queue<string>(HealthSnapshotLimit);ReadInto(reader,tail,health);return Result(tail,health);}
 public static DiagnosticLogSelection SelectFiles(string path,int backups){if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("Log path is required","path");if(backups<0||backups>10)throw new ArgumentOutOfRangeException("backups");var tail=new Queue<string>(300);var health=new Queue<string>(HealthSnapshotLimit);for(int index=backups;index>=0;index--){string file=index==0?path:path+"."+index;if(!File.Exists(file))continue;try{using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(stream,Encoding.UTF8,true))ReadInto(reader,tail,health);}catch(FileNotFoundException){}catch(DirectoryNotFoundException){}}return Result(tail,health);}
 public static string[] SelectHealthFiles(string dedicatedPath,int dedicatedBackups,string legacyPath,int legacyBackups){var unique=new HashSet<string>(StringComparer.Ordinal);var samples=new List<Tuple<DateTimeOffset,string>>();Action<string,int> read=(path,backups)=>{if(string.IsNullOrWhiteSpace(path))return;var selected=SelectFiles(path,backups);foreach(string line in selected.Health)if(unique.Add(line)){DateTimeOffset stamp;string first=line.Split(new[]{' ','\t'},2)[0];if(!DateTimeOffset.TryParse(first,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out stamp))stamp=DateTimeOffset.MinValue;samples.Add(Tuple.Create(stamp,line));}};read(dedicatedPath,dedicatedBackups);read(legacyPath,legacyBackups);var ordered=samples.OrderBy(x=>x.Item1).ToArray();int start=Math.Max(0,ordered.Length-HealthSnapshotLimit);return ordered.Skip(start).Select(x=>x.Item2).ToArray();}
 static void ReadInto(TextReader reader,Queue<string> tail,Queue<string> health){string line;while((line=reader.ReadLine())!=null){if(tail.Count==300)tail.Dequeue();tail.Enqueue(line);if(IsHealthSnapshot(line)){if(health.Count==HealthSnapshotLimit)health.Dequeue();health.Enqueue(line);}}}
 static DiagnosticLogSelection Result(Queue<string> tail,Queue<string> health){return new DiagnosticLogSelection {Tail=tail.ToArray(),Health=health.ToArray()};}
 static bool IsHealthSnapshot(string line){return line.StartsWith("HEALTH uptime=",StringComparison.Ordinal)||line.StartsWith("HEALTH pid=",StringComparison.Ordinal)||line.IndexOf(" HEALTH uptime=",StringComparison.Ordinal)>=0||line.IndexOf(" HEALTH pid=",StringComparison.Ordinal)>=0;}
}
internal static class DiagnosticHealthSummary {
 static readonly Regex fields=new Regex(@"(?<key>[A-Za-z][A-Za-z0-9]*)=(?<value>\S+)",RegexOptions.Compiled);
 public static string Format(string[] lines){
  if(lines==null||lines.Length==0)return "Нет снимков здоровья winws2.\r\n";
  var identities=new HashSet<string>(StringComparer.Ordinal);var output=new List<string>();string previousIdentity=null,lastIdentity=null,lastPid=null,lastStarted=null;int transitions=0;DateTimeOffset? firstTime=null,lastTime=null;int recognized=0;
  foreach(string line in lines){if(string.IsNullOrEmpty(line))continue;recognized++;var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(Match m in fields.Matches(line))values[m.Groups["key"].Value]=m.Groups["value"].Value;
   var stamp=Regex.Match(line,@"^(?<time>\S+)\s+HEALTH\b");DateTimeOffset parsed;if(stamp.Success&&DateTimeOffset.TryParse(stamp.Groups["time"].Value,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out parsed)){if(!firstTime.HasValue)firstTime=parsed;lastTime=parsed;}
   string pid=Get(values,"pid"),started=Get(values,"startedUtc");if(pid==""||started=="")continue;string identity=pid+"|"+started;identities.Add(identity);if(previousIdentity!=null&&!string.Equals(previousIdentity,identity,StringComparison.Ordinal))transitions++;previousIdentity=identity;lastIdentity=identity;lastPid=pid;lastStarted=started;
  }
  output.Add("Снимков здоровья: "+recognized.ToString(System.Globalization.CultureInfo.InvariantCulture));
  if(firstTime.HasValue&&lastTime.HasValue)output.Add("Период снимков (UTC): "+firstTime.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)+" — "+lastTime.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture));
  AppendSampleGapSummary(output,lines);
  if(identities.Count==0){output.Add("Экземпляров процесса: не определено (старые записи без PID и времени запуска)");output.Add("Смен процесса между снимками: не определено");}
  else{output.Add("Экземпляров процесса: "+identities.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));output.Add("Смен процесса между снимками: "+transitions.ToString(System.Globalization.CultureInfo.InvariantCulture));output.Add("Последний процесс: PID "+lastPid+", запуск UTC: "+lastStarted);AppendLatestProcessMetrics(output,lines,lastIdentity);}
  AppendSystemTcpSummary(output,lines);
  AppendSystemUdpSummary(output,lines);
  AppendInterfaceIpSummary(output,lines);
  output.Add("TCP-, UDP- и IP-счётчики относятся ко всему компьютеру и активным сетевым интерфейсам, а не только к winws2; адреса и порты соединений не сохраняются.");
  output.Add("Сводка использует сохранённые снимки HEALTH; пропуски или старые записи без PID могут скрыть перезапуски.");
  return string.Join("\r\n",output)+"\r\n";
 }
 static void AppendSampleGapSummary(List<string> output,string[] lines){DateTimeOffset? previous=null,largestFrom=null,largestTo=null;TimeSpan largest=TimeSpan.Zero;int longGaps=0,dated=0;foreach(string line in lines){var stamp=Regex.Match(line??"",@"^(?<time>\S+)\s+HEALTH\b");DateTimeOffset current;if(!stamp.Success||!DateTimeOffset.TryParse(stamp.Groups["time"].Value,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out current))continue;dated++;if(previous.HasValue){TimeSpan gap=current-previous.Value;if(gap>=TimeSpan.Zero){if(gap>TimeSpan.FromMinutes(10))longGaps++;if(gap>largest){largest=gap;largestFrom=previous.Value;largestTo=current;}}}if(!previous.HasValue||current>=previous.Value)previous=current;}if(dated<2){output.Add("Разрывы снимков более 10 мин: не оценить (меньше двух временных отметок)");return;}string interval=largest.TotalMinutes.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);string period=largestFrom.HasValue?" ("+largestFrom.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture)+" — "+largestTo.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture)+" UTC)":"";output.Add("Разрывы снимков более 10 мин: "+longGaps.ToString(System.Globalization.CultureInfo.InvariantCulture)+"; максимальный интервал: "+interval+" мин"+period);}
 static void AppendLatestProcessMetrics(List<string> output,string[] lines,string identity){ulong firstCpu=0,lastCpu=0,firstWorking=0,lastWorking=0,firstPrivate=0,lastPrivate=0;int samples=0;foreach(string line in lines){var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(Match m in fields.Matches(line))values[m.Groups["key"].Value]=m.Groups["value"].Value;if(Get(values,"pid")+"|"+Get(values,"startedUtc")!=identity)continue;ulong cpu,working,privateBytes;if(!ulong.TryParse(Get(values,"cpuMs"),out cpu)||!ulong.TryParse(Get(values,"workingSet"),out working)||!ulong.TryParse(Get(values,"privateBytes"),out privateBytes))continue;if(samples++==0){firstCpu=cpu;firstWorking=working;firstPrivate=privateBytes;}lastCpu=cpu;lastWorking=working;lastPrivate=privateBytes;}
  if(samples>0){ulong cpuDelta=lastCpu>=firstCpu?lastCpu-firstCpu:0;output.Add("CPU-время последнего процесса: "+lastCpu.ToString(System.Globalization.CultureInfo.InvariantCulture)+" мс"+(samples>1?" (дельта по его снимкам: "+cpuDelta.ToString(System.Globalization.CultureInfo.InvariantCulture)+" мс)":""));output.Add("Рабочая память последнего процесса: "+firstWorking.ToString(System.Globalization.CultureInfo.InvariantCulture)+" → "+lastWorking.ToString(System.Globalization.CultureInfo.InvariantCulture)+" байт");output.Add("Частная память последнего процесса: "+firstPrivate.ToString(System.Globalization.CultureInfo.InvariantCulture)+" → "+lastPrivate.ToString(System.Globalization.CultureInfo.InvariantCulture)+" байт");}
 }
 static void AppendSystemTcpSummary(List<string> output,string[] lines){
  string[] keys={"established","synSent","timeWait","closeWait","other","systemTcp"},names={"Established","SYN_SENT","TIME_WAIT","CLOSE_WAIT","Other","total"};ulong[] first=null,last=null,maxima=null;string[] maximumAt=null;int available=0;
  foreach(string line in lines){if(string.IsNullOrEmpty(line))continue;var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(Match m in fields.Matches(line))values[m.Groups["key"].Value]=m.Groups["value"].Value;bool captured;if(!bool.TryParse(Get(values,"systemTcpAvailable"),out captured)||!captured)continue;var counters=new ulong[keys.Length];bool valid=true;for(int i=0;i<keys.Length;i++)if(!ulong.TryParse(Get(values,keys[i]),out counters[i])){valid=false;break;}if(!valid)continue;string time=HealthTimestamp(line);if(first==null){first=(ulong[])counters.Clone();maxima=(ulong[])counters.Clone();maximumAt=Enumerable.Repeat(time,keys.Length).ToArray();}last=counters;for(int i=0;i<keys.Length;i++)if(counters[i]>maxima[i]){maxima[i]=counters[i];maximumAt[i]=time;}available++;}
  if(available==0){output.Add("Системные TCP-состояния: недоступны");return;}
  output.Add("Системные TCP-состояния (доступно в "+available.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+" снимках): Established "+FormatCounter(first[0],last[0])+"; SYN_SENT "+FormatCounter(first[1],last[1])+"; TIME_WAIT "+FormatCounter(first[2],last[2])+"; CLOSE_WAIT "+FormatCounter(first[3],last[3])+"; Other "+FormatCounter(first[4],last[4])+"; total "+FormatCounter(first[5],last[5]));
  var peaks=new List<string>();for(int i=0;i<names.Length;i++)peaks.Add(names[i]+"="+maxima[i].ToString(System.Globalization.CultureInfo.InvariantCulture)+" ("+maximumAt[i]+")");output.Add("Максимумы за период: "+string.Join("; ",peaks));
 }
 static void AppendSystemUdpSummary(List<string> output,string[] lines){AppendSystemUdpFamilySummary(output,lines,"IPv4","systemUdp4Available",new[]{"udp4Received","udp4Sent","udp4Discarded","udp4Errors"});AppendSystemUdpFamilySummary(output,lines,"IPv6","systemUdp6Available",new[]{"udp6Received","udp6Sent","udp6Discarded","udp6Errors"});}
 static void AppendSystemUdpFamilySummary(List<string> output,string[] lines,string family,string availabilityKey,string[] keys){ulong[] first=null,last=null;int available=0;foreach(string line in lines){if(string.IsNullOrEmpty(line))continue;var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(Match m in fields.Matches(line))values[m.Groups["key"].Value]=m.Groups["value"].Value;bool captured;if(!bool.TryParse(Get(values,availabilityKey),out captured)||!captured)continue;var counters=new ulong[keys.Length];bool valid=true;for(int i=0;i<keys.Length;i++)if(!ulong.TryParse(Get(values,keys[i]),out counters[i])){valid=false;break;}if(!valid)continue;if(first==null)first=(ulong[])counters.Clone();last=counters;available++;}if(available==0){output.Add("Системный UDP "+family+": счётчики недоступны");return;}string[] names={"received","sent","discarded","errors"};var deltas=new List<string>();for(int i=0;i<keys.Length;i++)deltas.Add(names[i]+" "+FormatCounter(first[i],last[i])+(last[i]>=first[i]?" (дельта +"+(last[i]-first[i]).ToString(System.Globalization.CultureInfo.InvariantCulture)+")":" (счётчик сбросился или переполнился)"));output.Add("Системный UDP "+family+" (снимки "+available.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"): "+string.Join("; ",deltas));}
 static void AppendInterfaceIpSummary(List<string> output,string[] lines){string[] keys={"ipRxErrors","ipRxDiscarded","ipTxErrors","ipTxDiscarded"},names={"принятые ошибки","принятые отброшенные","отправленные ошибки","отправленные отброшенные"};ulong[] first=null,last=null;int available=0;foreach(string line in lines){if(string.IsNullOrEmpty(line))continue;var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(Match m in fields.Matches(line))values[m.Groups["key"].Value]=m.Groups["value"].Value;bool captured;if(!bool.TryParse(Get(values,"systemIpAvailable"),out captured)||!captured)continue;var counters=new ulong[keys.Length];bool valid=true;for(int i=0;i<keys.Length;i++)if(!ulong.TryParse(Get(values,keys[i]),out counters[i])){valid=false;break;}if(!valid)continue;if(first==null)first=(ulong[])counters.Clone();last=counters;available++;}if(available==0){output.Add("Счётчики IP активных сетевых интерфейсов: недоступны");return;}var metrics=new List<string>();for(int i=0;i<keys.Length;i++)metrics.Add(names[i]+" "+FormatCounter(first[i],last[i])+(last[i]>=first[i]?" (дельта +"+(last[i]-first[i]).ToString(System.Globalization.CultureInfo.InvariantCulture)+")":" (счётчик сбросился или интерфейс изменился)"));output.Add("Сетевые интерфейсы (снимки "+available.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+lines.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"): "+string.Join("; ",metrics));}
 static string HealthTimestamp(string line){var stamp=Regex.Match(line??"",@"^(?<time>\S+)\s+HEALTH\b");DateTimeOffset parsed;return stamp.Success&&DateTimeOffset.TryParse(stamp.Groups["time"].Value,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out parsed)?parsed.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'",System.Globalization.CultureInfo.InvariantCulture):"время неизвестно";}
 static string FormatCounter(ulong first,ulong last){return first.ToString(System.Globalization.CultureInfo.InvariantCulture)+" -> "+last.ToString(System.Globalization.CultureInfo.InvariantCulture);}
 static string Get(Dictionary<string,string> values,string key){string value;return values.TryGetValue(key,out value)?value:"";}
}
internal sealed class RepairFileBatch:IDisposable {
 sealed class AppliedFile {public string Destination,Backup;public bool Existed;}
 readonly string root;readonly List<AppliedFile> applied=new List<AppliedFile>();bool rolledBack,complete,rollbackFailed;
 public RepairFileBatch(string root){this.root=Path.GetFullPath(root);Directory.CreateDirectory(this.root);}
 public void Apply(IEnumerable<Tuple<string,string>> changes){try{int index=0;foreach(var change in changes){string staged=Path.GetFullPath(change.Item1),destination=Path.GetFullPath(change.Item2);Directory.CreateDirectory(Path.GetDirectoryName(destination));var item=new AppliedFile {Destination=destination,Existed=File.Exists(destination)};if(item.Existed){item.Backup=Path.Combine(root,"backup-"+(index++).ToString("D5"));File.Replace(staged,destination,item.Backup);}else File.Move(staged,destination);applied.Add(item);}}catch(Exception error){try{Rollback();}catch(Exception rollback){throw new AggregateException("Замена runtime остановлена; не удалось полностью восстановить прежние файлы.",error,rollback);}throw;}}
 public void Rollback(){if(complete||rolledBack)return;var errors=new List<Exception>();for(int i=applied.Count-1;i>=0;i--){var item=applied[i];try{if(item.Existed){if(File.Exists(item.Backup)){if(File.Exists(item.Destination))File.Replace(item.Backup,item.Destination,null);else File.Move(item.Backup,item.Destination);}}else if(File.Exists(item.Destination))File.Delete(item.Destination);}catch(Exception e){errors.Add(e);}}rolledBack=true;if(errors.Count>0){rollbackFailed=true;throw new AggregateException("Не удалось откатить все заменённые runtime файлы.",errors);}}
 public void Complete(){complete=true;}
 public void Dispose(){if(!complete&&!rolledBack)try{Rollback();}catch{}if(!rollbackFailed&&Directory.Exists(root))try{Directory.Delete(root,true);}catch{}}
}
public static class Convenience {
 public static string LaunchTaskName="Zapret2Manager-"+WindowsIdentity.GetCurrent().User.Value;
 public static void SaveLaunchSettings(UiPreferences preferences,bool autoStart){
  Core.Guard();var oldPreferences=Preferences();var settings=Core.Load();bool original=settings.AutoStart;uint? originalStart=null;
  using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+Core.Service)){if(key!=null)originalStart=Convert.ToUInt32(key.GetValue("Start",3));}
  try{SavePreferences(preferences);if(originalStart.HasValue)Core.Startup(autoStart);if(original!=autoStart){settings.AutoStart=autoStart;Core.Write(Core.PathOf("manager-settings.json"),settings);}}
  catch{try{SavePreferences(oldPreferences);}catch{}if(originalStart.HasValue)try{Core.ConfigureService(Core.Service,start:originalStart.Value);}catch{}throw;}
 }
 public static UiPreferences Preferences(){try{return File.Exists(Core.PathOf("ui-preferences.json"))?Core.Read<UiPreferences>(Core.PathOf("ui-preferences.json")):new UiPreferences();}catch{return new UiPreferences();}}
 public static void SaveUiPreferences(UiPreferences p){Core.Write(Core.PathOf("ui-preferences.json"),p);}
 public static void SavePreferences(UiPreferences p){
  p=WindowPlacement.Preserve(p,Preferences());
  string name=LaunchTaskName;
  Type type=Type.GetTypeFromProgID("Schedule.Service");dynamic scheduler=Activator.CreateInstance(type);scheduler.Connect();dynamic folder=scheduler.GetFolder("\\");
  if(p.PanelAutoStart){dynamic task=scheduler.NewTask(0);task.RegistrationInfo.Description="Панель Zaper в системном трее";task.Principal.UserId=WindowsIdentity.GetCurrent().Name;task.Principal.LogonType=3;task.Principal.RunLevel=1;task.Settings.Enabled=true;task.Settings.DisallowStartIfOnBatteries=false;task.Settings.StopIfGoingOnBatteries=false;task.Settings.ExecutionTimeLimit="PT0S";dynamic trigger=task.Triggers.Create(9);trigger.UserId=WindowsIdentity.GetCurrent().Name;dynamic action=task.Actions.Create(0);action.Path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Zapret2Manager.exe");action.Arguments="--tray";action.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;folder.RegisterTaskDefinition(name,task,6,WindowsIdentity.GetCurrent().Name,null,3,null);}
  else{try{folder.GetTask(name);folder.DeleteTask(name,0);}catch(FileNotFoundException){}catch(System.Runtime.InteropServices.COMException e){if(e.ErrorCode!=unchecked((int)0x80070002))throw;}}
  SaveUiPreferences(p);
 }
 public static async Task<string> Repair(CancellationToken token){
  Core.Guard();var backup=File.Exists(Core.PathOf("config.txt"))&&File.Exists(Core.PathOf("manager-base.txt"))?Core.Backup():null;
  bool running=Core.State()=="Running";string archive=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"repair-runtime.zip");
  if(!File.Exists(archive))throw new FileNotFoundException("Встроенная копия восстановления отсутствует. Запустите полный установщик.");
  string configPath=Core.PathOf("config.txt");byte[] oldConfig=File.Exists(configPath)?File.ReadAllBytes(configPath):null;
  string transactionRoot=Path.Combine(Core.Root,".zaper-repair-"+Guid.NewGuid().ToString("N"));
  using(var batch=new RepairFileBatch(transactionRoot)){
   var changes=new List<Tuple<string,string>>();
   try{
    using(var zip=ZipFile.OpenRead(archive)){
     var manifestEntry=zip.GetEntry("runtime-sha256.json");if(manifestEntry==null)throw new Exception("В копии восстановления нет контрольных сумм");
     Dictionary<string,string> hashes;using(var reader=new StreamReader(manifestEntry.Open()))hashes=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,string>>(reader.ReadToEnd());if(hashes==null)throw new Exception("Некорректный список контрольных сумм в копии восстановления");
     var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);foreach(var item in zip.Entries){SafeDestination(Core.Root,item.FullName);if(!seen.Add(item.FullName))throw new Exception("Повторный путь в копии восстановления: "+item.FullName);}
     // Verify the archive before stopping the service or staging any runtime file.
     foreach(var h in hashes){var entry=zip.GetEntry(h.Key.Replace('\\','/'));if(entry==null||string.IsNullOrEmpty(entry.Name))throw new Exception("Копия восстановления неполная: "+h.Key);using(var sha=System.Security.Cryptography.SHA256.Create())using(var stream=entry.Open()){if(!string.Equals(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""),h.Value,StringComparison.OrdinalIgnoreCase))throw new Exception("Повреждена копия восстановления: "+h.Key);}}
     foreach(var entry in zip.Entries){token.ThrowIfCancellationRequested();if(string.IsNullOrEmpty(entry.Name))continue;string destination=SafeDestination(Core.Root,entry.FullName);bool immutable=hashes.ContainsKey(entry.FullName.Replace('/','\\'))||entry.FullName=="runtime-sha256.json";
      if(!immutable&&File.Exists(destination))continue;
      if(File.Exists(destination)){using(var a=entry.Open())using(var b=File.OpenRead(destination))using(var sha=System.Security.Cryptography.SHA256.Create()){if(sha.ComputeHash(a).SequenceEqual(sha.ComputeHash(b)))continue;}}
      string staged=SafeDestination(Path.Combine(transactionRoot,"staged"),entry.FullName);Directory.CreateDirectory(Path.GetDirectoryName(staged));using(var input=entry.Open())using(var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);changes.Add(Tuple.Create(staged,destination));
     }
    }
    token.ThrowIfCancellationRequested();if(Core.State()!="NotInstalled")Core.Control("Off");else Exclusions.Stop();
    batch.Apply(changes);
    Core.Preflight();var text=Core.Build(Core.Load());await Core.Validate(text,token);Core.AtomicWriteText(configPath,text+"\r\n",Encoding.ASCII);
    await Exclusions.Ensure();if(Core.State()=="NotInstalled")await Core.Install(token);else if(running)Core.Control("On");
    batch.Complete();return "Проверка пройдена. Восстановлено файлов: "+changes.Count+". Конфигурация проверена, службы настроены. "+(backup==null?"":"Копия настроек сохранена в истории.");
   }catch(Exception error){var rollbackErrors=new List<Exception>();try{batch.Rollback();}catch(Exception e){rollbackErrors.Add(e);}try{if(oldConfig==null){if(File.Exists(configPath))File.Delete(configPath);}else Core.AtomicWrite(configPath,oldConfig);}catch(Exception e){rollbackErrors.Add(e);}if(rollbackErrors.Count==0&&running&&Core.State()!="Running")try{Core.Control("On");}catch(Exception e){rollbackErrors.Add(e);}if(rollbackErrors.Count>0)throw new AggregateException("Восстановление не завершилось; часть исходного состояния восстановить не удалось.",new[]{error}.Concat(rollbackErrors));throw;}
  }
 }
 public static string SafeDestination(string root,string relative){string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;string full=Path.GetFullPath(Path.Combine(root,relative.Replace('/',Path.DirectorySeparatorChar)));if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new Exception("Недопустимый путь в архиве");return full;}
 public static string Redact(string text){
  text=text.Replace(Core.Root,"[INSTALL]");text=Regex.Replace(text,@"(?i)[A-Z]:[/\\]Users[/\\][^/\\""<>\r\n]+","[USER]");
  text=Regex.Replace(text,@"(?im)(authorization\s*:\s*)[^\r\n]+","$1[REDACTED]");
  text=Regex.Replace(text,@"(?i)([a-z][a-z0-9+.-]*://)[^/\s@]+@","$1[REDACTED]@");
  text=Regex.Replace(text,@"(?im)(Proxy включён:[ \t]*)(?:(?:https?://)|(?:https?=))?[^/\s;@=]+:[^/\s;@=]+@","$1[REDACTED]@");
  text=Regex.Replace(text,@"(?im)(VPN включён:)[ \t]*[^|\r\n]+","$1 [интерфейс скрыт]");
  return Regex.Replace(text,@"(?i)((?:password|passwd|secret|token|api[_-]?key)\s*[""']?\s*[=:]\s*)(?:""[^""\r\n]*""|[^\s,;]+)","$1[REDACTED]");
 }
 static string SystemSummary(){var values=new List<string>{"Architecture: "+(Environment.Is64BitOperatingSystem?"x64":"x86"),"CLR: "+Environment.Version};try{using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){if(key!=null){values.Add("Windows: "+Convert.ToString(key.GetValue("ProductName","unknown")));string release=Convert.ToString(key.GetValue("DisplayVersion",key.GetValue("ReleaseId","")));if(release!="")values.Add("Windows release: "+release);string build=Convert.ToString(key.GetValue("CurrentBuildNumber","unknown"));string revision=Convert.ToString(key.GetValue("UBR",""));values.Add("Build: "+build+(revision==""?"":"."+revision));}else values.Add("Windows: unavailable");}}catch{values.Add("Windows: unavailable");values.Add("Build: unavailable");}return string.Join("\r\n",values);}
 public static void ExportDiagnostics(string file){
  string destination=Path.GetFullPath(file),directory=Path.GetDirectoryName(destination),temporary=Path.Combine(directory,Path.GetFileName(destination)+"."+Guid.NewGuid().ToString("N")+".tmp");
  try{
   using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
    Add(zip,"summary.txt","Zaper "+System.Reflection.Assembly.GetExecutingAssembly().GetName().Version+"\r\nUTC: "+DateTime.UtcNow.ToString("o")+"\r\n"+SystemSummary()+"\r\nСлужба: "+Core.State()+"\r\nИсключения: "+Exclusions.State()+"\r\n"+Core.Context());
    foreach(string name in new[]{"config.txt","manager-settings.json","runtime-sha256.json","zapret2-engine-status.json","app-exclusions-status.json"})if(File.Exists(Core.PathOf(name)))Add(zip,name,File.ReadAllText(Core.PathOf(name)));
    var c=Exclusions.Load();Add(zip,"excluded-applications.txt",string.Join("\r\n",(c.Applications??new string[0]).Select(Path.GetFileName)));
    foreach(string name in new[]{"native-manager.log","engine-service.log","exclusions-service.log"}){string path=Core.PathOf(name);bool engineLog=name=="engine-service.log",exists=File.Exists(path)||(engineLog&&Enumerable.Range(1,BoundedLog.RotationCount).Any(index=>File.Exists(path+"."+index)));if(!exists)continue;DiagnosticLogSelection selected;if(engineLog)selected=DiagnosticLogReader.SelectFiles(path,BoundedLog.RotationCount);else using(var reader=File.OpenText(path))selected=DiagnosticLogReader.Select(reader);Add(zip,name,string.Join("\r\n",selected.Tail));}
    string healthPath=Core.PathOf("engine-health.log"),enginePath=Core.PathOf("engine-service.log");string[] health=DiagnosticLogReader.SelectHealthFiles(healthPath,BoundedLog.RotationCount,enginePath,BoundedLog.RotationCount);if(health.Length>0){Add(zip,"engine-health-history.txt",string.Join("\r\n",health));Add(zip,"engine-health-summary.txt",DiagnosticHealthSummary.Format(health));}
   }
   if(File.Exists(destination))File.Replace(temporary,destination,null);else File.Move(temporary,destination);
  }finally{if(File.Exists(temporary))File.Delete(temporary);}
 }
 static void Add(ZipArchive zip,string name,string value){using(var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false)))writer.Write(Redact(value));}
 public static string[] History(){string root=Core.PathOf("native-backups");return Directory.Exists(root)?Directory.GetDirectories(root).Where(d=>File.Exists(Path.Combine(d,"native-manifest.json"))).OrderByDescending(d=>Path.GetFileName(d)).ToArray():new string[0];}
 public static async Task RestoreHistory(string directory,CancellationToken token){
  Core.Guard();string full=SafeDestination(Core.Root,"native-backups/"+Path.GetFileName(directory));if(!string.Equals(Path.GetFullPath(directory),full,StringComparison.OrdinalIgnoreCase))throw new Exception("Недопустимая копия");
  var settings=Core.Read<Settings>(Path.Combine(full,"manager-settings.json"));await Core.Validate(Core.Build(settings,File.ReadAllText(Path.Combine(full,"manager-base.txt"))),token);
  var current=Core.Backup();try{Core.Restore(Core.Read<Snapshot>(Path.Combine(full,"native-manifest.json")));}catch{Core.Restore(current);throw;}
 }
 public static SavedProfile Profile(string name){var c=Exclusions.Load();return new SavedProfile {Name=name,Settings=Core.Load(),Applications=c.Applications,ExclusionsEnabled=c.Enabled};}
 public static Settings Preset(bool gaming){var s=Core.Load();s.Game=gaming?"udp":"off";s.IPSet="loaded";return s;}
 public static async Task<string> ImportProfile(SavedProfile p,CancellationToken token){
  if(p==null||p.Settings==null)throw new Exception("Не найден профиль настроек");await Core.Validate(Core.Build(p.Settings),token);var previous=Core.Backup();var old=Exclusions.Load();
  string[] apps=(p.Applications??new string[0]).Select(Exclusions.Normalize).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  try{await Core.Apply(p.Settings,token);await Exclusions.Save(new ExclusionConfig {Enabled=p.ExclusionsEnabled,Applications=apps});}catch{Core.Restore(previous);Exclusions.Save(old).GetAwaiter().GetResult();throw;}
  return "Профиль применён. Приложений в исключениях: "+apps.Length+". Не найдено EXE на этом ПК: "+((p.Applications??new string[0]).Length-apps.Length);
 }
}
}
