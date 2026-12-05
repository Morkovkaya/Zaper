using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZapretManager {
public class UpdateForm:Form {
 readonly TextBox details=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
 readonly Button check=new Button {Text="Проверить релиз",AutoSize=true};
 readonly Button download=new Button {Text="Скачать проверенный установщик",AutoSize=true,Enabled=false};
 Dictionary<string,object> asset;
 readonly HttpClient client=new HttpClient {Timeout=TimeSpan.FromSeconds(30)};
 bool closed;
 const string Repo="Morkovkaya/Zaper";

 public static string ExplainCheckFailure(Exception error){
  if(error==null)return "Не удалось проверить GitHub. Повторите попытку позже.";
  for(Exception current=error;current!=null;current=current.InnerException){
   if(current is TaskCanceledException||current is TimeoutException)return "Истекло время ожидания ответа от GitHub. Проверьте подключение и повторите.";
   var socket=current as SocketException;
   if(socket!=null){
    if(socket.SocketErrorCode==SocketError.HostNotFound||socket.SocketErrorCode==SocketError.NoData||socket.SocketErrorCode==SocketError.TryAgain)return "Не удалось разрешить DNS-имя GitHub. Проверьте DNS и настройки proxy.";
    if(socket.SocketErrorCode==SocketError.TimedOut)return "Истекло время ожидания ответа от GitHub. Проверьте подключение и повторите.";
    if(socket.SocketErrorCode==SocketError.ConnectionRefused||socket.SocketErrorCode==SocketError.NetworkDown||socket.SocketErrorCode==SocketError.NetworkUnreachable||socket.SocketErrorCode==SocketError.HostUnreachable)return "Не удалось установить сетевое соединение с GitHub. Проверьте интернет и настройки proxy.";
   }
   if(current is AuthenticationException)return "Не удалось установить защищённое TLS-соединение с GitHub. Проверьте дату и время Windows, proxy и сертификаты.";
   var web=current as WebException;
   if(web==null)continue;
   if(web.Status==WebExceptionStatus.NameResolutionFailure||web.Status==WebExceptionStatus.ProxyNameResolutionFailure)return "Не удалось разрешить DNS-имя GitHub или proxy. Проверьте DNS и настройки proxy.";
   if(web.Status==WebExceptionStatus.TrustFailure||web.Status==WebExceptionStatus.SecureChannelFailure)return "Не удалось установить защищённое TLS-соединение с GitHub. Проверьте дату и время Windows, proxy и сертификаты.";
   if(web.Status==WebExceptionStatus.ConnectFailure||web.Status==WebExceptionStatus.SendFailure||web.Status==WebExceptionStatus.ReceiveFailure)return "Не удалось установить сетевое соединение с GitHub. Проверьте интернет и настройки proxy.";
   if(web.Status==WebExceptionStatus.Timeout)return "Истекло время ожидания ответа от GitHub. Проверьте подключение и повторите.";
  }
  return "Не удалось проверить GitHub: "+(string.IsNullOrWhiteSpace(error.Message)?"неизвестная ошибка":error.Message);
 }

 public UpdateForm(){
  Text="Обновление приложения";Size=new Size(850,580);StartPosition=FormStartPosition.CenterParent;Padding=new Padding(18);
  var top=new FlowLayoutPanel {Dock=DockStyle.Top,Height=125};
  top.Controls.Add(new Label {Text="Публичный репозиторий: "+Repo+". Токен для проверки и скачивания релиза не нужен.",Width=790,Height=35});
  top.Controls.Add(check);top.Controls.Add(download);
  var page=new Button {Text="Открыть Releases",AutoSize=true};
  page.Name="openReleases";page.Click+=(s,e)=>Process.Start(new ProcessStartInfo("https://github.com/"+Repo+"/releases") {UseShellExecute=true});
  var local=new Button {Name="installLocal",Text="Установить скачанный файл…",AutoSize=true};
  local.Click+=(s,e)=>{using(var picker=new OpenFileDialog {Filter="Установщик Zapret 2 (*.exe)|*.exe"})if(picker.ShowDialog(this)==DialogResult.OK)Install(picker.FileName);};
  var other=new Button {Name="otherActions",Text="Другие действия ▾",AutoSize=true,AccessibleDescription="Открыть страницу релизов или выбрать скачанный установщик"};
  var otherMenu=new ContextMenuStrip();otherMenu.Items.Add(new ToolStripMenuItem("Открыть Releases") {Name="openReleases",Tag=page});otherMenu.Items.Add(new ToolStripMenuItem("Установить скачанный файл…") {Name="installLocal",Tag=local});
  otherMenu.ItemClicked+=(s,e)=>{var action=e.ClickedItem.Tag as Button;if(action!=null)action.PerformClick();};other.ContextMenuStrip=otherMenu;other.Click+=(s,e)=>otherMenu.Show(other,new Point(0,other.Height));top.Controls.Add(other);
  var source=new LinkLabel {Name="sourceCode",Text="Исходный код на GitHub",Dock=DockStyle.Bottom,Height=28,LinkColor=UiTheme.Accent};source.LinkClicked+=(s,e)=>Process.Start(new ProcessStartInfo("https://github.com/"+Repo) {UseShellExecute=true});
  Controls.Add(details);Controls.Add(source);Controls.Add(top);UiTheme.Apply(this);
  details.Text="Текущая версия: "+System.Reflection.Assembly.GetExecutingAssembly().GetName().Version+"\r\nПроверьте последний релиз здесь. Скачивание сверяет SHA-256 и запускает установщик; ваши настройки сохраняются. Ручной выбор файла — в меню «Другие действия».\r\nОбновление движка проверяется отдельно в разделе «Обслуживание».\r\n\r\nMIT License · ivanmorkovka1-ux\r\nЛицензии сторонних компонентов находятся в папке licenses.";
  client.DefaultRequestHeaders.UserAgent.ParseAdd("Zapret2Manager/3.8.30");
  check.Click+=async(s,e)=>await Check();download.Click+=async(s,e)=>await Download();
  FormClosed+=(s,e)=>{closed=true;client.Dispose();};
 }

 async Task Check(){
  check.Enabled=download.Enabled=false;asset=null;
  try{
   using(var response=await client.GetAsync("https://api.github.com/repos/"+Repo+"/releases/latest")){
    if(closed)return;
    if((int)response.StatusCode==404){details.Text="Публичный релиз не найден. Откройте Releases в браузере.";return;}
    if(!response.IsSuccessStatusCode){details.Text="GitHub вернул HTTP "+(int)response.StatusCode+". Проверьте подключение или повторите позже.";return;}
    var data=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(await response.Content.ReadAsStringAsync());
    if(closed)return;
    string tag=Convert.ToString(data["tag_name"]);details.Text="Релиз: "+tag+"\r\n\r\n"+Convert.ToString(data["body"]);
    var assets=(object[])data["assets"];
    asset=assets.Cast<Dictionary<string,object>>().FirstOrDefault(a=>Convert.ToString(a["name"]).StartsWith("Zapret2Manager-Setup-",StringComparison.Ordinal)&&Convert.ToString(a["name"]).EndsWith("-x64.exe",StringComparison.OrdinalIgnoreCase));
    string digest=asset!=null&&asset.ContainsKey("digest")?Convert.ToString(asset["digest"]):"";
    download.Enabled=System.Text.RegularExpressions.Regex.IsMatch(digest,@"^sha256:[0-9a-fA-F]{64}$");
    if(!download.Enabled)details.AppendText("\r\n\r\nАвтозагрузка недоступна: у Windows-установщика нет SHA-256 в метаданных GitHub. Используйте Releases в браузере.");
   }
  }catch(Exception e){if(!closed)details.Text=ExplainCheckFailure(e);}
  finally{if(!closed)check.Enabled=true;}
 }

 async Task Download(){
  if(asset==null)return;
  using(var picker=new SaveFileDialog {FileName=Path.GetFileName(Convert.ToString(asset["name"])),Filter="Установщик (*.exe)|*.exe"}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   download.Enabled=false;string temp=picker.FileName+"."+Guid.NewGuid().ToString("N")+".part";
   try{
    using(var request=new HttpRequestMessage(HttpMethod.Get,"https://api.github.com/repos/"+Repo+"/releases/assets/"+Convert.ToString(asset["id"]))){
     request.Headers.Accept.ParseAdd("application/octet-stream");
     using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead)){
      response.EnsureSuccessStatusCode();
      using(var input=await response.Content.ReadAsStreamAsync())using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))await input.CopyToAsync(file);
     }
    }
    using(var sha=System.Security.Cryptography.SHA256.Create())using(var file=File.OpenRead(temp)){
     string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
     if(!string.Equals("sha256:"+hash,Convert.ToString(asset["digest"]),StringComparison.OrdinalIgnoreCase))throw new Exception("SHA-256 скачанного файла не совпадает с метаданными GitHub");
    }
    if(closed)return;
    File.Copy(temp,picker.FileName,true);details.AppendText("\r\nSHA-256 проверена. Файл сохранён: "+picker.FileName);Install(picker.FileName);
   }catch(Exception e){if(!closed)details.Text="Скачивание не завершено: "+e.Message;}
   finally{if(File.Exists(temp))File.Delete(temp);if(!closed)download.Enabled=true;}
  }
 }

 void Install(string path){
  try{
   if(Core.OperationGate.CurrentCount==0)throw new Exception("Дождитесь завершения операции в приложении");
   Core.Guard();var version=FileVersionInfo.GetVersionInfo(path);
   if(!string.Equals((version.ProductName??"").Trim(),"Zapret 2 Manager",StringComparison.OrdinalIgnoreCase)&&!string.Equals((version.ProductName??"").Trim(),"Zaper",StringComparison.OrdinalIgnoreCase))throw new Exception("У выбранного файла нет ожидаемого имени установщика Zapret 2 Manager");
   if(MessageBox.Show(this,"Запустить выбранный установщик?\r\n"+path+"\r\nВерсия: "+version.ProductVersion+"\r\nПанель будет закрыта, настройки сохраняет установщик.","Обновление",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   Process.Start(new ProcessStartInfo(path) {UseShellExecute=true,Verb="runas"});var main=Owner as MainForm;Close();if(main!=null)main.ExitApp();
  }catch(Exception e){MessageBox.Show(this,e.Message,"Обновление не запущено");}
 }
}
}
