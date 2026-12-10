using System;
using System.IO;
using System.Text;

namespace ZapretManager {
internal static class BoundedLog {
 static readonly object gate=new object();
 static readonly UTF8Encoding encoding=new UTF8Encoding(false);
 const long DefaultMaxBytes=4L*1024*1024;
 public const int RotationCount=2;
 public static void Append(string path,string line){Append(path,line,DefaultMaxBytes,RotationCount);}
 internal static void Append(string path,string line,long maxBytes,int backups){
  if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("Log path is required","path");if(maxBytes<1||maxBytes>int.MaxValue)throw new ArgumentOutOfRangeException("maxBytes");if(backups<0||backups>10)throw new ArgumentOutOfRangeException("backups");if(line==null)return;
  string full=Path.GetFullPath(path);byte[] bytes=EncodeTail(line+Environment.NewLine,maxBytes);lock(gate){Directory.CreateDirectory(Path.GetDirectoryName(full));if(File.Exists(full)){long length=new FileInfo(full).Length;if(length>0&&length+bytes.LongLength>maxBytes)try{Rotate(full,backups);}catch(IOException){return;}catch(UnauthorizedAccessException){return;}}
   using(var stream=new FileStream(full,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete))stream.Write(bytes,0,bytes.Length);
  }
 }
 static byte[] EncodeTail(string value,long maxBytes){if(encoding.GetByteCount(value)<=maxBytes)return encoding.GetBytes(value);int low=0,high=value.Length;while(low<high){int middle=low+(high-low)/2;if(encoding.GetByteCount(value.Substring(middle))<=maxBytes)high=middle;else low=middle+1;}if(low<value.Length&&char.IsLowSurrogate(value[low]))low++;return encoding.GetBytes(value.Substring(low));}
 static void Rotate(string path,int backups){if(backups==0){File.Delete(path);return;}string oldest=path+"."+backups;if(File.Exists(oldest))File.Delete(oldest);for(int index=backups-1;index>=1;index--){string source=path+"."+index,target=path+"."+(index+1);if(File.Exists(source)){if(File.Exists(target))File.Delete(target);File.Move(source,target);}}if(File.Exists(path))File.Move(path,path+".1");}
}
}
