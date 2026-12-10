using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace ZapretManager {
public static class BoundedLogTests {
 public static int Run(string report){var results=new List<string>();int failures=0;Action<bool,string> check=(ok,name)=>{results.Add((ok?"PASS: ":"FAIL: ")+name);if(!ok)failures++;};string root=Path.Combine(Path.GetTempPath(),"zaper-bounded-log-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);string path=Path.Combine(root,"engine-service.log");
  try{
   for(int i=0;i<10;i++)BoundedLog.Append(path,"entry-"+i,20,2);
   var files=new[]{path+".2",path+".1",path}.Where(File.Exists).ToArray();var actual=files.SelectMany(File.ReadAllLines).ToArray();check(actual.SequenceEqual(Enumerable.Range(4,6).Select(i=>"entry-"+i)),"log rotation retains the newest lines in chronological order across active and archived files");check(files.All(file=>new FileInfo(file).Length<=20)&&files.Length==3,"log rotation respects the per-file byte limit and configured archive count");
   string single=Path.Combine(root,"single.log");BoundedLog.Append(single,"first",64,0);BoundedLog.Append(single,"second",64,0);check(File.ReadAllLines(single).SequenceEqual(new[]{"first","second"}),"log append preserves lines when rotation is disabled and the limit is not reached");
   string locked=Path.Combine(root,"locked.log");BoundedLog.Append(locked,"old",8,1);BoundedLog.Append(locked,"123",8,1);byte[] before=File.ReadAllBytes(locked);using(var blocker=new FileStream(locked,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){BoundedLog.Append(locked,"next",8,1);check(new FileInfo(locked).Length<=8&&File.ReadAllBytes(locked).SequenceEqual(before),"failed rotation skips the incoming line instead of growing the active log past its byte limit");}BoundedLog.Append(locked,"next",8,1);check(File.Exists(locked+".1")&&File.ReadAllLines(locked).SequenceEqual(new[]{"next"}),"rotation resumes normally after the external file lock is released");
  }catch(Exception e){check(false,"bounded log test completed: "+e.GetBaseException().Message);}finally{try{Directory.Delete(root,true);}catch{}}
  Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report)));File.WriteAllLines(report,results,Encoding.UTF8);return failures==0?0:1;
 }
}
}
