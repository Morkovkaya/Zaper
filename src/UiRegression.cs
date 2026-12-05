using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace ZapretManager {
public static class UiRegression {
 static IEnumerable<Control> All(Control parent){foreach(Control c in parent.Controls){yield return c;foreach(var child in All(c))yield return child;}}
 public static Task<int> Run(){
  string directory=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests");Directory.CreateDirectory(directory);var report=new List<string>();int failures=0;
  Action<bool,string> check=(ok,name)=>{report.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};
  check(CurlCommand.Route(null).StartsWith("-q --noproxy \"*\"",StringComparison.Ordinal),"direct curl route ignores curlrc and all proxy settings");check(CurlCommand.Route("127.0.0.1:10809").StartsWith("-q --noproxy \"\" --proxy \"http://127.0.0.1:10809\"",StringComparison.Ordinal),"explicit proxy curl route ignores curlrc and uses selected proxy");check(Network.HttpArguments(null,"body","https://example.test/").StartsWith("-q --noproxy \"*\"",StringComparison.Ordinal),"HTTP strategy probe bypasses ambient proxy");check(Network.HttpArguments("127.0.0.1:10809","body","https://example.test/").StartsWith("-q --noproxy \"\" --proxy \"http://127.0.0.1:10809\"",StringComparison.Ordinal),"HTTP proxy probe uses only its explicit proxy");check(Network.QuicArguments().StartsWith("-q --noproxy \"*\"",StringComparison.Ordinal),"QUIC probe is direct and ignores curlrc proxy overrides");
  var form=new MainForm();form.Shown+=async(s,e)=>{try{
   check(form.Text=="Zaper 3.8.25","short zaper window title");
   string actualServiceState=Core.State();var visibleServiceActions=All(form).OfType<Button>().Where(b=>new[]{"Включить zapret","Выключить zapret","Установить службу"}.Contains(b.Text)&&b.Visible).ToArray();check(visibleServiceActions.Length==1&&visibleServiceActions[0].Text==MainForm.ServiceActionText(actualServiceState),"home exposes one state-aware service action ("+string.Join(",",visibleServiceActions.Select(b=>b.Text))+"; state="+actualServiceState+")");
   check(All(form).OfType<Button>().Any(b=>b.Text=="Профили подключения"),"quick profile access remains available");
   check(All(form).OfType<Button>().Any(b=>b.Text=="Проверить подключение"),"network diagnostics remain available");
   check(All(form).OfType<Button>().Any(b=>b.Text=="Проверить подключение")&&!All(form).OfType<Button>().Any(b=>b.Text=="Проверить конфигурацию"),"one connection check replaces duplicate network and configuration buttons");
   check(All(form).OfType<Button>().Any(b=>b.Text=="Подобрать стратегию"),"simplified autotune action remains on home");
   check(!All(form).OfType<Button>().Any(b=>b.Text=="Перезапустить"),"redundant restart action is removed from home");
   Func<Control,bool> shownOnPage=c=>c.Visible&&c.Parent!=null&&c.Parent.Visible;
   form.SelectPage(0);check(!All(form).OfType<Button>().Any(b=>new[]{"Применить","Отменить подбор","Вернуть предыдущую","Результаты подбора","Включить лимит","Выключить лимит","Удалить службу"}.Any(x=>x==b.Text)&&shownOnPage(b)),"home hides advanced strategy and maintenance actions");
   form.SelectPage(2);check(All(form).OfType<Button>().Any(b=>b.Text=="Проверить подключение"&&shownOnPage(b)),"network diagnostics remain directly accessible");var diagnosticTools=All(form).OfType<Button>().FirstOrDefault(b=>b.Text.StartsWith("Дополнительные инструменты"));var historyAction=All(form).OfType<Button>().FirstOrDefault(b=>b.Text=="История и откат");var manualStrategy=All(form).OfType<Button>().FirstOrDefault(b=>b.Text=="Применить");check(diagnosticTools!=null&&historyAction!=null&&!shownOnPage(historyAction)&&manualStrategy!=null&&!shownOnPage(manualStrategy),"rare troubleshooting tools start collapsed");if(diagnosticTools!=null)diagnosticTools.PerformClick();check(historyAction!=null&&shownOnPage(historyAction)&&manualStrategy!=null&&shownOnPage(manualStrategy)&&shownOnPage(form.NetworkGraph),"expanding tools reveals history, strategy controls and latency graph");check(All(form).OfType<Button>().Any(b=>b.Text=="Отменить подбор"&&shownOnPage(b))&&All(form).OfType<Button>().Any(b=>b.Text=="Экспорт диагностики"&&shownOnPage(b)),"expanded troubleshooting retains cancellation and export");if(diagnosticTools!=null)diagnosticTools.PerformClick();
   var strategyChoice=All(form).OfType<ComboBox>().FirstOrDefault(c=>c.Items.Contains("Fake TLS Auto (оригинальный)"));var savedStrategy=Network.Find(Core.Load().StrategyId);check(strategyChoice!=null&&strategyChoice.Items.Count==Network.Candidates().Length&&Network.Candidates().Any(c=>c.Id=="split-568-4pda"),"manual strategy selector lists all original zapret strategies");check(strategyChoice!=null&&savedStrategy!=null&&Equals(strategyChoice.SelectedItem,savedStrategy.Name),"saved strategy is selected in manual selector");
   form.SelectPage(3);check(All(form).OfType<Button>().Any(b=>b.Text=="Удалить службу"&&shownOnPage(b))&&!All(form).OfType<Button>().Any(b=>b.Text=="Установить службу"&&shownOnPage(b)),"service removal remains in maintenance while installation is available on home");
   check(!All(form).OfType<Button>().Any(b=>b.Text=="О приложении"),"duplicate About button is removed from Maintenance");
   check(!All(form).OfType<Button>().Any(b=>b.Text=="График задержки"),"no separate graph launcher");
   check(!All(form).OfType<Button>().Any(b=>b.Text.Contains("Сервер матча")||b.Text.Contains("Проверить матч")),"no dedicated match-server controls");
   check(All(form).OfType<LatencyPanel>().Count()==1,"graph embedded directly in diagnostics");
   check(await form.NetworkGraph.TestLocal(),"embedded diagnostics graph plots real loopback samples");
   check(await ParallelDownload(),"UI stays responsive while direct download cancels stalled proxy route");
   check(!All(form).OfType<Button>().Any(b=>b.Text.Contains("Обновить Hosts"))&&All(form).OfType<Button>().Any(b=>b.Text=="Hosts"),"Hosts editor entry replaces misleading update button");
   check(All(form).OfType<Button>().Any(b=>b.Text=="Снять лимит"),"proxy upload limit has one clear disable action");
   form.SelectPage(2);check(!All(form).OfType<Button>().Any(b=>b.Text=="Снять лимит"&&shownOnPage(b)),"proxy upload controls stay in maintenance");
   form.SelectPage(3);var limitButton=All(form).OfType<Button>().FirstOrDefault(b=>b.Text=="Снять лимит");check(limitButton!=null&&shownOnPage(limitButton)==(Core.Proxy()!=""),"proxy upload controls are reachable in maintenance only while a proxy is active");
   using(var preferences=new PreferencesForm(()=>{})){check(preferences.Text=="Настройки запуска и трея","launch and tray window has requested title");check(!All(preferences).OfType<Label>().Any(l=>l.Text.Contains("Крестик")),"tray settings omit redundant close hint");check(All(preferences).OfType<CheckBox>().Count()==4,"panel, service, hidden startup and error options have descriptions");}
   using(var excluded=new ExclusionForm()){check(excluded.Text=="Zaper — исключения приложений","exclusions title uses capital Zaper without 2");}
   using(var updateInfo=new UpdateForm()){var updateControls=All(updateInfo).ToArray();check(updateControls.OfType<LinkLabel>().Any(l=>l.Name=="sourceCode")&&updateControls.OfType<TextBox>().Any(t=>t.Text.Contains("MIT License")),"app version, license and source are consolidated in the update window");}
   using(var picker=new AppPicker(p=>{})){picker.Show(form);Application.DoEvents();check(picker.TestIconsAndSelection(),"EXE icons display and selection survives filtering");picker.Close();}
   form.SelectPage(1);check(All(form).OfType<Button>().Any(b=>b.Text=="Настройки запуска и трея"&&b.Visible),"launch/tray entry is on Settings page");var wsModes=All(form).OfType<ComboBox>().FirstOrDefault(c=>c.Items.Contains("WS disorder")&&c.Items.Contains("WS disorder 2")&&c.Items.Contains("WS fake + disorder"));check(wsModes!=null&&wsModes.AccessibleDescription.Contains("снизить скорость"),"YouTube WS modes explain the possible speed tradeoff");check(wsModes!=null&&!shownOnPage(wsModes),"optional YouTube WS modes stay in advanced settings");var advancedSettings=All(form).OfType<Button>().FirstOrDefault(b=>b.Text.StartsWith("Дополнительные параметры"));if(advancedSettings!=null)advancedSettings.PerformClick();check(wsModes!=null&&shownOnPage(wsModes),"YouTube WS modes become available with advanced settings");form.SelectPage(3);check(!All(form).OfType<Button>().Any(b=>b.Text=="Настройки запуска и трея"&&b.Visible),"launch/tray entry removed from Maintenance");form.SelectPage(0);
   check(typeof(MainForm).GetMethod("Confirm")==null,"manual Discord confirmation removed");
   using(var graph=new LatencyForm()){bool passed=await graph.TestLocal();File.WriteAllText(Path.Combine(directory,"graph-test.txt"),(passed?"PASS":"FAIL")+": loopback ping samples plotted, counter updates, graph disposal");check(passed,"live graph loopback samples");}
   string root=Core.Root;string fixture=Path.Combine(directory,"startup-fixture");Directory.CreateDirectory(fixture);
   try{Core.Root=fixture;Core.Write(Core.PathOf("ui-preferences.json"),new UiPreferences {StartInTray=true});Program.TestStartupPreferences=true;using(var hidden=new MainForm()){hidden.Show();Application.DoEvents();check(hidden.StartedHidden,"saved StartInTray preference suppresses initial window");check(hidden.TestTray(),"initially hidden window restores and closes to tray");hidden.ExitApp();}Program.TestStartupPreferences=false;}finally{Core.Root=root;Program.TestStartupPreferences=false;}
   bool tray=form.TestTray();File.WriteAllText(Path.Combine(directory,"tray-test.txt"),(tray?"PASS":"FAIL")+": status/menu states, operation lock, minimize stays in taskbar, close hides to tray, and restore");check(tray,"tray lifecycle");
   Tests.Preview(form);Tests.PreviewExclusions();check(File.ReadAllText(Path.Combine(directory,"layout-test.txt")).Contains("Failures: 0"),"all pages fit default and minimum sizes");
  }catch(Exception ex){check(false,ex.ToString());}finally{form.ExitApp();check(form.IsDisposed&&form.TrayReleased,"explicit exit closes form and removes tray icon");File.AppendAllText(Path.Combine(directory,"tray-test.txt"),Environment.NewLine+(form.IsDisposed&&form.TrayReleased?"PASS":"FAIL")+": explicit exit closes form and removes tray icon");report.Add("Failures: "+failures);File.WriteAllLines(Path.Combine(directory,"ui-test.txt"),report);}};
  Application.Run(form);return Task.FromResult(failures==0?0:1);
 }
 static async Task<bool> ParallelDownload(){
  var direct=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);var proxy=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);direct.Start();proxy.Start();int beats=0;
  using(var timer=new System.Windows.Forms.Timer {Interval=25}){timer.Tick+=(s,e)=>beats++;timer.Start();try{
   var good=Task.Run(async()=>{using(var peer=await direct.AcceptTcpClientAsync()){var stream=peer.GetStream();var buffer=new byte[4096];await stream.ReadAsync(buffer,0,buffer.Length);await Task.Delay(150);byte[] data=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 11\r\nConnection: close\r\n\r\n1.2.3.0/24\n");await stream.WriteAsync(data,0,data.Length);}});
   var slow=Task.Run(async()=>{using(var peer=await proxy.AcceptTcpClientAsync()){await Task.Delay(1000);}});
   string value=await Downloads.FetchRoutes("http://127.0.0.1:"+((System.Net.IPEndPoint)direct.LocalEndpoint).Port+"/list",new[]{null,"127.0.0.1:"+((System.Net.IPEndPoint)proxy.LocalEndpoint).Port},System.Threading.CancellationToken.None);await Task.WhenAll(good,slow);return Core.ValidateIPSet(value)==1&&beats>0;
  }finally{timer.Stop();direct.Stop();proxy.Stop();}}
 }
}
}
