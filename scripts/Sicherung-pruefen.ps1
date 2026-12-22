[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$ArchivePath,
 [string]$ReportPath,
 [ValidateRange(1,100000)][int]$MaxEntries=10000,
 [ValidateRange(1,2147483647)][long]$MaxUncompressedBytes=1073741824,
 [ValidateRange(1,10000)][int]$MaxCompressionRatio=1000
)
$ErrorActionPreference='Stop'
$archive=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath)
if(!(Test-Path -LiteralPath $archive -PathType Leaf)){throw 'Archivdatei fehlt.'}
if($ReportPath){
 $report=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportPath)
 if([String]::Equals($archive,$report,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $report)){throw 'Berichtsziel muss neu und vom Archiv getrennt sein.'}
}
Add-Type -AssemblyName System.IO.Compression
if(!('CitaviArchiveCheckV1' -as [type])){
 Add-Type -ReferencedAssemblies 'System.dll','System.Core.dll','System.IO.Compression.dll' -TypeDefinition @'
using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
public sealed class CitaviArchiveMemberV1 {
 public string name, sha256; public long bytes;
}
public sealed class CitaviArchiveReportV1 {
 public int schema=1, memberCount, attachmentCount;
 public string archivePath, archiveSha256, inspectedUtc;
 public long archiveBytes, totalUncompressedBytes;
 public bool extracted=false, databaseOpened=false, sqliteHeaderVerified=true, crcVerified=true, titleCountVerified=false;
 public CitaviArchiveMemberV1 database;
 public List<CitaviArchiveMemberV1> attachments=new List<CitaviArchiveMemberV1>();
}
public static class CitaviArchiveCheckV1 {
 static uint[] Table() {
  var t=new uint[256]; for(uint n=0;n<256;n++){uint c=n;for(int k=0;k<8;k++)c=(c&1)!=0?0xedb88320U^(c>>1):c>>1;t[n]=c;}return t;
 }
 static readonly uint[] CrcTable=Table();
 static string Hex(byte[] data){return BitConverter.ToString(data).Replace("-","").ToLowerInvariant();}
 // Parse bounded classic ZIP central directory for independent CRC expectations.
 // ZIP64, encrypted and multipart archives are rejected rather than partially checked.
 static List<uint> Crcs(FileStream f,int maxEntries) {
  if(f.Length<22)throw new InvalidDataException("ZIP-Endverzeichnis fehlt.");
  int size=(int)Math.Min(f.Length,65557);byte[] tail=new byte[size];f.Position=f.Length-size;
  int read=0;while(read<size){int n=f.Read(tail,read,size-read);if(n==0)throw new EndOfStreamException();read+=n;}
  int end=-1;for(int i=size-22;i>=0;i--)if(BitConverter.ToUInt32(tail,i)==0x06054b50U && i+22+BitConverter.ToUInt16(tail,i+20)==size){end=i;break;}
  if(end<0)throw new InvalidDataException("ZIP-Endverzeichnis ungueltig.");
  ushort count=BitConverter.ToUInt16(tail,end+10);
  uint length=BitConverter.ToUInt32(tail,end+12),offset=BitConverter.ToUInt32(tail,end+16);
  if(BitConverter.ToUInt16(tail,end+4)!=0||BitConverter.ToUInt16(tail,end+6)!=0||BitConverter.ToUInt16(tail,end+8)!=count||count==65535||length==uint.MaxValue||offset==uint.MaxValue)
   throw new InvalidDataException("ZIP64 oder mehrteilige Archive werden nicht unterstuetzt.");
  if(count>maxEntries||(long)offset+length!=f.Length-size+end)throw new InvalidDataException("ZIP-Anzahl oder Verzeichnisgrenze ungueltig.");
  var result=new List<uint>();f.Position=offset;
  using(var b=new BinaryReader(f,Encoding.UTF8,true))for(int i=0;i<count;i++){
   if(f.Position+46>(long)offset+length||b.ReadUInt32()!=0x02014b50U)throw new InvalidDataException("ZIP-Eintrag ungueltig.");
   b.ReadUInt16();ushort needed=b.ReadUInt16(),flags=b.ReadUInt16();b.ReadUInt16();b.ReadUInt32();
   uint crc=b.ReadUInt32(),compressed=b.ReadUInt32(),uncompressed=b.ReadUInt32();
   ushort name=b.ReadUInt16(),extra=b.ReadUInt16(),comment=b.ReadUInt16(),disk=b.ReadUInt16();b.ReadUInt16();b.ReadUInt32();uint local=b.ReadUInt32();
   if(needed>=45||(flags&1)!=0||disk!=0||compressed==uint.MaxValue||uncompressed==uint.MaxValue||local==uint.MaxValue||local>=offset)
    throw new InvalidDataException("ZIP64, Verschluesselung oder Dateiversatz nicht unterstuetzt.");
   long next=f.Position+name+extra+comment;if(next>(long)offset+length)throw new InvalidDataException("ZIP-Verzeichnis abgeschnitten.");
   f.Position=next;result.Add(crc);
  }
  if(f.Position!=(long)offset+length)throw new InvalidDataException("Zusaetzliche ZIP-Verzeichnisdaten nicht unterstuetzt.");
  return result;
 }
 public static CitaviArchiveReportV1 Inspect(string path,int maxEntries,long maxBytes,int maxRatio) {
  using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
   if(f.Length>maxBytes+16777216L)throw new InvalidDataException("Archivdatei ueberschreitet die Groessengrenze.");
   var result=new CitaviArchiveReportV1{archivePath=path,archiveBytes=f.Length,inspectedUtc=DateTime.UtcNow.ToString("o")};
   using(var hash=SHA256.Create())result.archiveSha256=Hex(hash.ComputeHash(f));
   var crcs=Crcs(f,maxEntries);f.Position=0;
   using(var zip=new ZipArchive(f,ZipArchiveMode.Read,true)) {
    if(zip.Entries.Count!=crcs.Count||zip.Entries.Count>maxEntries)throw new InvalidDataException("ZIP-Anzahl widerspruechlich.");
    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int index=0,databases=0;
    foreach(var e in zip.Entries) {
     uint expectedCrc=crcs[index++];string name=e.FullName.Replace('\\','/');
     if(String.IsNullOrWhiteSpace(name)||name.StartsWith("/")||name.Contains(":"))throw new InvalidDataException("Unsicherer ZIP-Pfad.");
     foreach(char c in name)if(Char.IsControl(c))throw new InvalidDataException("Steuerzeichen im ZIP-Pfad.");
     string plain=name.TrimEnd('/');foreach(string part in plain.Split('/'))if(part=="."||part==".."||String.IsNullOrEmpty(part)||part.Trim()!=part||part.EndsWith("."))throw new InvalidDataException("Unsicherer ZIP-Pfadteil.");
     if(!names.Add(plain)||((e.ExternalAttributes>>16)&0xf000)==0xa000)throw new InvalidDataException("Doppelter Pfad oder symbolischer Link.");
     bool directory=name.EndsWith("/");
     if(e.Length<0||e.Length>maxBytes-result.totalUncompressedBytes||e.CompressedLength<0||
        (e.Length>0&&(e.CompressedLength==0||(double)e.Length/e.CompressedLength>maxRatio)))throw new InvalidDataException("Archivgroesse oder Kompressionsverhaeltnis ueberschritten.");
     if(directory&&e.Length!=0)throw new InvalidDataException("Verzeichniseintrag mit Inhalt.");
     var member=new CitaviArchiveMemberV1{name=name,bytes=e.Length};uint crc=0xffffffffU;long actual=0;
     byte[] head=new byte[16];int headCount=0;
     using(var sha=SHA256.Create())using(var input=e.Open()) {
      byte[] buffer=new byte[65536];int n;
      while((n=input.Read(buffer,0,buffer.Length))>0){
       if(n>maxBytes-result.totalUncompressedBytes-actual)throw new InvalidDataException("Entpackte Daten ueberschreiten Grenze.");
       for(int i=0;i<n;i++){crc=CrcTable[(crc^buffer[i])&255]^(crc>>8);if(headCount<16)head[headCount++]=buffer[i];}
       sha.TransformBlock(buffer,0,n,buffer,0);actual+=n;
      }
      sha.TransformFinalBlock(new byte[0],0,0);member.sha256=Hex(sha.Hash);
     }
     if(actual!=e.Length||(crc^0xffffffffU)!=expectedCrc)throw new InvalidDataException("ZIP-Laenge oder CRC stimmt nicht.");
     result.totalUncompressedBytes+=actual;
     if(!directory&&name.EndsWith(".ctv6",StringComparison.OrdinalIgnoreCase)){
      databases++;if(headCount!=16||Encoding.ASCII.GetString(head)!="SQLite format 3\0")throw new InvalidDataException("CT V6 hat keinen SQLite-Dateikopf.");result.database=member;
     } else if(!directory && ("/"+name).IndexOf("/Citavi Attachments/",StringComparison.OrdinalIgnoreCase)>=0)result.attachments.Add(member);
    }
    if(databases!=1)throw new InvalidDataException("Genau eine .ctv6-Projektdatei erforderlich.");
    result.memberCount=zip.Entries.Count;result.attachmentCount=result.attachments.Count;return result;
   }
  }
 }
}
'@
}
$result=[CitaviArchiveCheckV1]::Inspect($archive,$MaxEntries,$MaxUncompressedBytes,$MaxCompressionRatio)
if($ReportPath){
 $bytes=[Text.UTF8Encoding]::new($false,$true).GetBytes((ConvertTo-Json -InputObject $result -Depth 6))
 $stream=[IO.File]::Open($report,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
 try{$stream.Write($bytes,0,$bytes.Length);$stream.Flush($true)}finally{$stream.Dispose()}
}
$result
