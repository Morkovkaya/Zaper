using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace ZapretManager {
public static class UdpDiagnosticsTests {
 public static int Run(string report){var results=new List<string>();int failures=0;Action<bool,string> check=(ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};
  try{
   var sample=EngineHealth.Snapshot(Process.GetCurrentProcess(),DateTime.UtcNow.AddMinutes(-1),DateTime.UtcNow,true,"");
   check(sample.Udp4StatsAvailable||sample.Udp6StatsAvailable,"health snapshot exposes UDP statistics on at least one IP family");
   check((!sample.Udp4StatsAvailable||sample.Udp4DatagramsReceived>=0&&sample.Udp4DatagramsSent>=0&&sample.Udp4DatagramsDiscarded>=0&&sample.Udp4DatagramsWithErrors>=0)&&(!sample.Udp6StatsAvailable||sample.Udp6DatagramsReceived>=0&&sample.Udp6DatagramsSent>=0&&sample.Udp6DatagramsDiscarded>=0&&sample.Udp6DatagramsWithErrors>=0),"available UDP counters are non-negative");
   check(!sample.IpInterfaceStatsAvailable||sample.IpReceivedErrors>=0&&sample.IpReceivedDiscarded>=0&&sample.IpSentErrors>=0&&sample.IpSentDiscarded>=0,"available active-interface IP counters are non-negative");
   string formatted=EngineHealth.FormatLogLine(new EngineHealth {Udp4StatsAvailable=true,Udp4DatagramsReceived=10,Udp4DatagramsSent=20,Udp4DatagramsDiscarded=3,Udp4DatagramsWithErrors=4,Udp6StatsAvailable=true,Udp6DatagramsReceived=5,Udp6DatagramsSent=6,Udp6DatagramsDiscarded=1,Udp6DatagramsWithErrors=2});
   check(formatted.Contains("systemUdp4Available=True")&&formatted.Contains("udp4Received=10")&&formatted.Contains("udp4Discarded=3")&&formatted.Contains("systemUdp6Available=True")&&formatted.Contains("udp6Errors=2")&&!formatted.Contains("127.0.0.1"),"health log includes aggregate IPv4/IPv6 UDP metrics and no endpoint data");
   formatted=EngineHealth.FormatLogLine(new EngineHealth {IpInterfaceStatsAvailable=true,IpReceivedErrors=11,IpReceivedDiscarded=12,IpSentErrors=13,IpSentDiscarded=14});
   check(formatted.Contains("systemIpAvailable=True")&&formatted.Contains("ipRxErrors=11")&&formatted.Contains("ipRxDiscarded=12")&&formatted.Contains("ipTxErrors=13")&&formatted.Contains("ipTxDiscarded=14")&&!formatted.Contains("Loopback"),"health log includes anonymous aggregate active-interface IP error and discard counters");
   string[] history={
    "2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=True udp4Received=100 udp4Sent=50 udp4Discarded=2 udp4Errors=1 systemUdp6Available=True udp6Received=40 udp6Sent=30 udp6Discarded=0 udp6Errors=0",
    "2026-12-10T00:15:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=True udp4Received=200 udp4Sent=90 udp4Discarded=7 udp4Errors=3 systemUdp6Available=True udp6Received=100 udp6Sent=80 udp6Discarded=2 udp6Errors=3"};
   string summary=DiagnosticHealthSummary.Format(history);
   check(summary.Contains("Системный UDP IPv4 (снимки 2/2): received 100 -> 200 (дельта +100); sent 50 -> 90 (дельта +40); discarded 2 -> 7 (дельта +5); errors 1 -> 3 (дельта +2)"),"health summary computes IPv4 UDP deltas across snapshots");
   check(summary.Contains("Системный UDP IPv6 (снимки 2/2): received 40 -> 100 (дельта +60); sent 30 -> 80 (дельта +50); discarded 0 -> 2 (дельта +2); errors 0 -> 3 (дельта +3)"),"health summary computes IPv6 UDP deltas across snapshots");
   string unavailable=DiagnosticHealthSummary.Format(new[]{"2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=False systemUdp6Available=False"});
   check(unavailable.Contains("Системный UDP IPv4: счётчики недоступны")&&unavailable.Contains("Системный UDP IPv6: счётчики недоступны"),"health summary clearly marks unavailable UDP statistics");
   string interfaces=DiagnosticHealthSummary.Format(new[]{"2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemIpAvailable=True ipRxErrors=2 ipRxDiscarded=3 ipTxErrors=4 ipTxDiscarded=5","2026-12-10T00:05:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemIpAvailable=True ipRxErrors=7 ipRxDiscarded=8 ipTxErrors=9 ipTxDiscarded=10"});
   check(interfaces.Contains("Сетевые интерфейсы (снимки 2/2): принятые ошибки 2 -> 7 (дельта +5); принятые отброшенные 3 -> 8 (дельта +5); отправленные ошибки 4 -> 9 (дельта +5); отправленные отброшенные 5 -> 10 (дельта +5)"),"health summary correlates interface-level IP error and discard deltas without storing interface names or endpoints");
   string reset=DiagnosticHealthSummary.Format(new[]{"2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemIpAvailable=True ipRxErrors=7 ipRxDiscarded=4 ipTxErrors=9 ipTxDiscarded=2","2026-12-10T00:05:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemIpAvailable=True ipRxErrors=1 ipRxDiscarded=1 ipTxErrors=2 ipTxDiscarded=1"});
   check(reset.Contains("счётчик сбросился или интерфейс изменился")&&!reset.Contains("дельта -"),"health summary labels interface counter resets instead of reporting negative packet loss");
   string unavailableIp=DiagnosticHealthSummary.Format(new[]{"2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemIpAvailable=False"});
   check(unavailableIp.Contains("Счётчики IP активных сетевых интерфейсов: недоступны"),"health summary explicitly marks unavailable interface counters");
  }catch(Exception e){check(false,"UDP diagnostics test completed: "+e.GetBaseException().Message);}
  Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report)));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;
 }
}
}
