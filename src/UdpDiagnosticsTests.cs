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
   string formatted=EngineHealth.FormatLogLine(new EngineHealth {Udp4StatsAvailable=true,Udp4DatagramsReceived=10,Udp4DatagramsSent=20,Udp4DatagramsDiscarded=3,Udp4DatagramsWithErrors=4,Udp6StatsAvailable=true,Udp6DatagramsReceived=5,Udp6DatagramsSent=6,Udp6DatagramsDiscarded=1,Udp6DatagramsWithErrors=2});
   check(formatted.Contains("systemUdp4Available=True")&&formatted.Contains("udp4Received=10")&&formatted.Contains("udp4Discarded=3")&&formatted.Contains("systemUdp6Available=True")&&formatted.Contains("udp6Errors=2")&&!formatted.Contains("127.0.0.1"),"health log includes aggregate IPv4/IPv6 UDP metrics and no endpoint data");
   string[] history={
    "2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=True udp4Received=100 udp4Sent=50 udp4Discarded=2 udp4Errors=1 systemUdp6Available=True udp6Received=40 udp6Sent=30 udp6Discarded=0 udp6Errors=0",
    "2026-12-10T00:15:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=True udp4Received=200 udp4Sent=90 udp4Discarded=7 udp4Errors=3 systemUdp6Available=True udp6Received=100 udp6Sent=80 udp6Discarded=2 udp6Errors=3"};
   string summary=DiagnosticHealthSummary.Format(history);
   check(summary.Contains("Системный UDP IPv4 (снимки 2/2): received 100 -> 200 (дельта +100); sent 50 -> 90 (дельта +40); discarded 2 -> 7 (дельта +5); errors 1 -> 3 (дельта +2)"),"health summary computes IPv4 UDP deltas across snapshots");
   check(summary.Contains("Системный UDP IPv6 (снимки 2/2): received 40 -> 100 (дельта +60); sent 30 -> 80 (дельта +50); discarded 0 -> 2 (дельта +2); errors 0 -> 3 (дельта +3)"),"health summary computes IPv6 UDP deltas across snapshots");
   string unavailable=DiagnosticHealthSummary.Format(new[]{"2026-12-10T00:00:00Z HEALTH pid=1 startedUtc=2026-12-10T00:00:00Z systemUdp4Available=False systemUdp6Available=False"});
   check(unavailable.Contains("Системный UDP IPv4: счётчики недоступны")&&unavailable.Contains("Системный UDP IPv6: счётчики недоступны"),"health summary clearly marks unavailable UDP statistics");
  }catch(Exception e){check(false,"UDP diagnostics test completed: "+e.GetBaseException().Message);}
  Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report)));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;
 }
}
}
