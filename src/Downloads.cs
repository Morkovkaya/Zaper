using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
namespace ZapretManager {
internal static class CurlCommand {
 public static string Route(string proxy){return "-q "+(proxy==null?"--noproxy \"*\"":"--noproxy \"\" --proxy "+Core.Quote(proxy.Contains("://")?proxy:"http://"+proxy));}
}
public static class Downloads {
 internal static string FormatIPSetFailure(IEnumerable<Tuple<string,string>> failures){var details=(failures??Enumerable.Empty<Tuple<string,string>>()).Where(f=>f!=null).Select(f=>{string host=(f.Item1??"источник").Replace("\r"," ").Replace("\n"," ").Trim();string reason=(f.Item2??"неизвестная ошибка").Replace("\r"," ").Replace("\n"," ").Trim();return host+": "+reason;}).ToArray();return "IP-список недоступен на официальных адресах. "+(details.Length==0?"Причина не определена.":"Причины: "+string.Join("; ",details)+".")+" Прежний список не изменён.";}
 public static async Task<string> Fetch(string url,CancellationToken token){
   var modes=new List<string>{null};string proxy=Core.Proxy();
   if(!string.IsNullOrWhiteSpace(proxy)){if(proxy.Contains("=")){var match=System.Text.RegularExpressions.Regex.Match(proxy,@"(?:^|;)https?=([^;]+)");proxy=match.Success?match.Groups[1].Value:"";}if(proxy!="")modes.Add(proxy);}
   return await FetchRoutes(url,modes,token);
 }
 internal static async Task<string> FetchRoutes(string url,IEnumerable<string> modes,CancellationToken token){
  using(var stop=CancellationTokenSource.CreateLinkedTokenSource(token)){
   // Each route runs off the UI thread, including its subprocess cleanup on cancellation.
   var pending=modes.Select(p=>Task.Run(()=>FetchRoute(url,p,stop.Token))).ToList();var errors=new List<Exception>();
   try{while(pending.Count>0){token.ThrowIfCancellationRequested();var done=await Task.WhenAny(pending);pending.Remove(done);try{return await done;}catch(OperationCanceledException){token.ThrowIfCancellationRequested();}catch(Exception e){errors.Add(e);}}throw new IOException("Не удалось загрузить данные напрямую и через доступный proxy. Текущие файлы сохранены.",errors.LastOrDefault());}
   finally{stop.Cancel();foreach(var job in pending)try{job.GetAwaiter().GetResult();}catch{}}
  }
 }
 static async Task<string> FetchRoute(string url,string proxy,CancellationToken token){
  var args=CurlCommand.Route(proxy)+" --fail --location --compressed --silent --show-error --connect-timeout 5 --max-time 18 --max-filesize 4194304 --user-agent zaper/"+Program.Version+" "+Core.Quote(url);
  var result=await Core.Run(Path.Combine(Environment.SystemDirectory,"curl.exe"),args,token,21000);
  if(result.Exit!=0||string.IsNullOrWhiteSpace(result.Output))throw new IOException("Источник недоступен: "+new Uri(url).Host+" (curl "+result.Exit+")");return result.Output;
 }
 public static async Task<string> IPSet(CancellationToken token){
  var sources=new[]{"https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/ipset-service.txt","https://api.github.com/repos/Flowseal/zapret-discord-youtube/contents/.service/ipset-service.txt"};var failures=new List<Tuple<string,string>>();
  foreach(var source in sources){try{string text=await Fetch(source,token);if(source.Contains("api.github.com")){var data=Core.Json.Deserialize<Dictionary<string,object>>(text);text=Encoding.UTF8.GetString(Convert.FromBase64String(Convert.ToString(data["content"])));}Core.ValidateIPSet(text);return text;}catch(OperationCanceledException){throw;}catch(Exception e){failures.Add(Tuple.Create(new Uri(source).Host,e.Message));}}
  throw new IOException(FormatIPSetFailure(failures),failures.Count==0?null:new AggregateException(failures.Select(f=>new IOException(f.Item1+": "+f.Item2))));
 }
}
}
