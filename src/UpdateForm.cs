using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ZapretManager {
public class UpdateForm:Form {
 readonly TextBox details=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
 readonly Button check=new Button {Name="checkRelease",Text="Проверить релиз",AutoSize=true};
 readonly Button download=new Button {Name="downloadRelease",Text="Скачать проверенный установщик",AutoSize=true,Enabled=false};
 readonly ComboBox channels=new ComboBox {Name="updateChannel",DropDownStyle=ComboBoxStyle.DropDownList,Width=170};
 Dictionary<string,object> asset;
 Dictionary<string,object> release;
 readonly HttpClient client;
 string proxyConfigurationError;
 bool closed;
 const string Repo="Morkovkaya/Zaper";
 static readonly System.Text.RegularExpressions.Regex ChannelTag=new System.Text.RegularExpressions.Regex(@"^v(\d+)\.(\d+)\.(\d+)(?:-(beta|canary)\.(\d+))?$",System.Text.RegularExpressions.RegexOptions.Compiled);
 internal const long MaxInstallerBytes=512L*1024*1024;

 internal static Uri ParseHttpProxy(string setting){
  if(string.IsNullOrWhiteSpace(setting))return null;
  string value=setting.Trim();
  var https=System.Text.RegularExpressions.Regex.Match(value,@"(?:^|;)https=([^;]+)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  var http=System.Text.RegularExpressions.Regex.Match(value,@"(?:^|;)http=([^;]+)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  if(https.Success)value=https.Groups[1].Value.Trim();else if(http.Success)value=http.Groups[1].Value.Trim();
  if(value.IndexOf('=')>=0||value.StartsWith("socks",StringComparison.OrdinalIgnoreCase))throw new FormatException("Для обновлений поддерживается HTTP/HTTPS proxy; SOCKS и автоматические PAC-настройки требуют системного proxy Windows.");
  if(!value.Contains("://"))value="http://"+value;
  Uri uri;if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||!(uri.Scheme==Uri.UriSchemeHttp||uri.Scheme==Uri.UriSchemeHttps)||string.IsNullOrWhiteSpace(uri.Host)||uri.Port<1)throw new FormatException("Не удалось разобрать адрес HTTP/HTTPS proxy для обновлений.");
  return uri;
 }
 internal static HttpClientHandler CreateUpdateHandler(string setting){var handler=new HttpClientHandler {UseProxy=true};if(!string.IsNullOrWhiteSpace(setting))handler.Proxy=new WebProxy(ParseHttpProxy(setting));return handler;}
 internal static HttpClient CreateUpdateClient(string setting,out string error){try{error=null;return new HttpClient(CreateUpdateHandler(setting)) {Timeout=TimeSpan.FromSeconds(30)};}catch(FormatException e){error=e.Message;return new HttpClient(new HttpClientHandler {UseProxy=true}) {Timeout=TimeSpan.FromSeconds(30)};}}

 public static string ChannelOf(string tag){var match=ChannelTag.Match(tag??"");return !match.Success?null:(match.Groups[4].Success?match.Groups[4].Value:"release");}
 static string LoadChannel(){try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Zaper")){string value=key==null?null:Convert.ToString(key.GetValue("UpdateChannel"));return value=="beta"||value=="canary"?value:"release";}}catch{return "release";}}
 static void SaveChannel(string channel){using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Zaper")){if(key==null)throw new IOException("Не удалось сохранить настройки канала");key.SetValue("UpdateChannel",channel,RegistryValueKind.String);}}
 internal static void PromoteVerifiedFile(string temporary,string destination){string source=Path.GetFullPath(temporary),target=Path.GetFullPath(destination);if(string.Equals(source,target,StringComparison.OrdinalIgnoreCase)||!string.Equals(Path.GetDirectoryName(source),Path.GetDirectoryName(target),StringComparison.OrdinalIgnoreCase))throw new IOException("Проверенный файл должен находиться рядом с целевым файлом");if(File.Exists(target))File.Replace(source,target,null);else File.Move(source,target);}
 internal static long InstallerSize(IDictionary<string,object> item){try{long size=Convert.ToInt64(item["size"]);return size>0&&size<=MaxInstallerBytes?size:0;}catch{return 0;}}
 static bool HasVerifiedInstaller(IDictionary<string,object> item){string digest=item!=null&&item.ContainsKey("digest")?Convert.ToString(item["digest"]):"";return item!=null&&InstallerSize(item)>0&&System.Text.RegularExpressions.Regex.IsMatch(digest,@"^sha256:[0-9a-fA-F]{64}$");}
 internal static Dictionary<string,object> FindInstallerAsset(IDictionary<string,object> release){if(release==null)return null;string tag=Convert.ToString(release.ContainsKey("tag_name")?release["tag_name"]:"");if(!ChannelTag.IsMatch(tag))return null;var assets=release.ContainsKey("assets")?release["assets"] as IEnumerable:null;if(assets==null)return null;var installer=assets.Cast<object>().Select(a=>a as Dictionary<string,object>).FirstOrDefault(a=>a!=null&&Convert.ToString(a.ContainsKey("name")?a["name"]:"")=="Zapret2Manager-Setup-"+tag.Substring(1)+"-x64.exe");return HasVerifiedInstaller(installer)?installer:null;}
 internal void SetNetworkBusy(bool busy){check.Enabled=!busy;channels.Enabled=!busy;download.Enabled=!busy&&HasVerifiedInstaller(asset);}
 internal static async Task<long> CopyBounded(Stream input,Stream output,long expectedSize){if(input==null||output==null)throw new ArgumentNullException(input==null?"input":"output");if(expectedSize<1||expectedSize>MaxInstallerBytes)throw new InvalidDataException("Размер установщика вне допустимого диапазона");byte[] buffer=new byte[81920];long total=0;while(true){int read=await input.ReadAsync(buffer,0,buffer.Length);if(read==0)break;if(total+read>expectedSize)throw new InvalidDataException("Скачанный файл превышает размер, объявленный GitHub");await output.WriteAsync(buffer,0,read);total+=read;}if(total!=expectedSize)throw new InvalidDataException("Размер скачанного файла не совпадает с метаданными GitHub");return total;}
 public static Dictionary<string,object> SelectRelease(IEnumerable<Dictionary<string,object>> releases,string channel){
  if(channel!="release"&&channel!="beta"&&channel!="canary")throw new ArgumentException("Неизвестный канал обновлений");
  var candidates=new List<Tuple<long[],Dictionary<string,object>>>();
  foreach(var item in releases??Enumerable.Empty<Dictionary<string,object>>()){
   if(item==null)continue;
   string tag=Convert.ToString(item.ContainsKey("tag_name")?item["tag_name"]:"");var match=ChannelTag.Match(tag);
   if(!match.Success||ChannelOf(tag)!=channel||Convert.ToBoolean(item.ContainsKey("draft")?item["draft"]:false)||Convert.ToBoolean(item.ContainsKey("prerelease")?item["prerelease"]:false)!=(channel!="release"))continue;
   if(FindInstallerAsset(item)==null)continue;
   long[] version=new long[5];for(int i=0;i<3;i++)version[i]=long.Parse(match.Groups[i+1].Value);version[3]=channel=="release"?2:channel=="beta"?1:0;version[4]=match.Groups[5].Success?long.Parse(match.Groups[5].Value):0;
   candidates.Add(Tuple.Create(version,item));
  }
  if(candidates.Count==0)throw new InvalidOperationException("Для канала "+channel+" нет опубликованного установщика с корректными SHA-256 и размером");
  return candidates.OrderByDescending(c=>c.Item1,Comparer<long[]>.Create((a,b)=>{for(int i=0;i<a.Length;i++){int cmp=a[i].CompareTo(b[i]);if(cmp!=0)return cmp;}return 0;})).First().Item2;
 }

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
   if(current is AuthenticationException)return TlsFailure(current,false);
   var web=current as WebException;
   if(web==null)continue;
   if(web.Status==WebExceptionStatus.NameResolutionFailure||web.Status==WebExceptionStatus.ProxyNameResolutionFailure)return "Не удалось разрешить DNS-имя GitHub или proxy. Проверьте DNS и настройки proxy.";
   if(web.Status==WebExceptionStatus.TrustFailure)return TlsFailure(web,true);
   if(web.Status==WebExceptionStatus.SecureChannelFailure)return TlsFailure(web,false);
   if(web.Status==WebExceptionStatus.ConnectFailure||web.Status==WebExceptionStatus.SendFailure||web.Status==WebExceptionStatus.ReceiveFailure)return "Не удалось установить сетевое соединение с GitHub. Проверьте интернет и настройки proxy.";
   if(web.Status==WebExceptionStatus.Timeout)return "Истекло время ожидания ответа от GitHub. Проверьте подключение и повторите.";
  }
  return "Не удалось проверить GitHub: "+(string.IsNullOrWhiteSpace(error.Message)?"неизвестная ошибка":error.Message);
 }
 static string TlsFailure(Exception error,bool certificate){string detail=System.Text.RegularExpressions.Regex.Replace(error==null?"":(error.Message??""),@"\s+"," ").Trim();if(detail.Length>240)detail=detail.Substring(0,240)+"…";string route="";try{string proxy=Core.Proxy();route=proxy==""?" Запрос выполнялся без включённого proxy приложения.":" Запрос направлялся через настроенный HTTP proxy.";}catch{}return (certificate?"Сертификат TLS GitHub или proxy не прошёл проверку доверия.":"Не удалось согласовать защищённое TLS-соединение с GitHub.")+(detail==""?"":" Подробности: "+detail)+route+" Проверьте доступность GitHub по выбранному маршруту, системное время Windows и доверенные сертификаты. Проверка сертификатов не отключалась. Для ручного обновления откройте «Другие действия → Открыть Releases», скачайте установщик, сверьте SHA-256 и запустите его поверх текущей версии.";}

 public UpdateForm(){
  client=CreateUpdateClient(Core.Proxy(),out proxyConfigurationError);
  Text="Обновление приложения";Size=new Size(850,580);StartPosition=FormStartPosition.CenterParent;Padding=new Padding(18);
  var top=new FlowLayoutPanel {Dock=DockStyle.Top,Height=170};
  top.Controls.Add(new Label {Text="Публичный репозиторий: "+Repo+". Токен для проверки и скачивания релиза не нужен.",Width=790,Height=35});
  top.Controls.Add(new Label {Name="appVersion",Text="Версия приложения: "+Program.Version,Width=790,Height=22});
  channels.Items.AddRange(new object[]{"Release","Beta","Canary"});string savedChannel=LoadChannel();channels.SelectedIndex=savedChannel=="beta"?1:savedChannel=="canary"?2:0;
  var channelLabel=new Label {Text="Канал обновлений:",AutoSize=true,Padding=new Padding(0,7,0,0)};top.Controls.Add(channelLabel);top.Controls.Add(channels);
  top.Controls.Add(new Label {Name="channelWarning",Text="Beta и Canary могут содержать ошибки; Release остаётся стабильным каналом.",Width=790,Height=22});
  channels.SelectedIndexChanged+=(s,e)=>{string selected=channels.SelectedIndex==1?"beta":channels.SelectedIndex==2?"canary":"release";try{SaveChannel(selected);asset=null;release=null;download.Enabled=false;details.Text="Канал выбран: "+selected+". Проверьте доступный релиз.";}catch(Exception error){details.Text="Не удалось сохранить канал: "+error.Message;}};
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
  client.DefaultRequestHeaders.UserAgent.ParseAdd("Zapret2Manager/"+Program.Version);
  check.Click+=async(s,e)=>await Check();download.Click+=async(s,e)=>await Download();
  FormClosed+=(s,e)=>{closed=true;client.Dispose();};
 }

 async Task Check(){
  if(proxyConfigurationError!=null){details.Text="Не удалось проверить GitHub: "+proxyConfigurationError;return;}
  asset=null;release=null;SetNetworkBusy(true);
  try{
   string channel=Convert.ToString(channels.SelectedIndex==1?"beta":channels.SelectedIndex==2?"canary":"release");
   string endpoint="https://api.github.com/repos/"+Repo+(channel=="release"?"/releases/latest":"/releases?per_page=100");
   using(var response=await client.GetAsync(endpoint)){
    if(closed)return;
    if((int)response.StatusCode==404){details.Text="Публичный релиз не найден. Откройте Releases в браузере.";return;}
    if(!response.IsSuccessStatusCode){details.Text="GitHub вернул HTTP "+(int)response.StatusCode+". Проверьте подключение или повторите позже.";return;}
    string responseText=await response.Content.ReadAsStringAsync();var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
    var data=channel=="release"?serializer.Deserialize<Dictionary<string,object>>(responseText):SelectRelease(((object[])serializer.DeserializeObject(responseText)).Cast<Dictionary<string,object>>(),channel);
    if(closed)return;
    if(channel=="release")data=SelectRelease(new[]{data},channel);
    release=data;
    string tag=Convert.ToString(data["tag_name"]);details.Text="Релиз: "+tag+"\r\n\r\n"+Convert.ToString(data["body"]);
    asset=FindInstallerAsset(data);
    if(!HasVerifiedInstaller(asset))details.AppendText("\r\n\r\nАвтозагрузка недоступна: у Windows-установщика нет корректных SHA-256 и размера. Используйте Releases в браузере.");
   }
  }catch(Exception e){if(!closed)details.Text=ExplainCheckFailure(e);}
  finally{if(!closed)SetNetworkBusy(false);}
 }

 async Task Download(){
  if(proxyConfigurationError!=null){details.Text="Не удалось скачать установщик: "+proxyConfigurationError;return;}
  if(!HasVerifiedInstaller(asset))return;
  using(var picker=new SaveFileDialog {FileName=Path.GetFileName(Convert.ToString(asset["name"])),Filter="Установщик (*.exe)|*.exe"}){
   if(picker.ShowDialog(this)!=DialogResult.OK)return;
   var selectedAsset=asset;
   long expectedSize=InstallerSize(selectedAsset);
   if(!HasVerifiedInstaller(selectedAsset)||expectedSize<=0)return;
   SetNetworkBusy(true);string temp=picker.FileName+"."+Guid.NewGuid().ToString("N")+".part";
   try{
    using(var request=new HttpRequestMessage(HttpMethod.Get,"https://api.github.com/repos/"+Repo+"/releases/assets/"+Convert.ToString(selectedAsset["id"]))){
     request.Headers.Accept.ParseAdd("application/octet-stream");
     using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead)){
      response.EnsureSuccessStatusCode();
      if(response.Content.Headers.ContentLength.HasValue&&response.Content.Headers.ContentLength.Value!=expectedSize)throw new InvalidDataException("Размер ответа не совпадает с метаданными GitHub");
      using(var input=await response.Content.ReadAsStreamAsync())using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))await CopyBounded(input,file,expectedSize);
     }
    }
    using(var sha=System.Security.Cryptography.SHA256.Create())using(var file=File.OpenRead(temp)){
     string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
     if(!string.Equals("sha256:"+hash,Convert.ToString(selectedAsset["digest"]),StringComparison.OrdinalIgnoreCase))throw new Exception("SHA-256 скачанного файла не совпадает с метаданными GitHub");
    }
    if(closed)return;
    PromoteVerifiedFile(temp,picker.FileName);details.AppendText("\r\nSHA-256 проверена. Файл сохранён: "+picker.FileName);Install(picker.FileName);
   }catch(Exception e){if(!closed)details.Text="Скачивание не завершено: "+e.Message;}
   finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}if(!closed)SetNetworkBusy(false);}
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
