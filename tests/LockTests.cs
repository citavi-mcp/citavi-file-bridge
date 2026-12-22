using System;
using System.IO;
public class LockTests {
 public static int Main(string[] args){
  try {
   string project=Path.Combine(args[0],"Synthetic.ctv6");
   Directory.CreateDirectory(args[0]);
   using(var first=CitaviMacro.AcquireProjectLock(project)){
    bool rejected=false;try{using(var second=CitaviMacro.AcquireProjectLock(project)){} }catch(IOException){rejected=true;}
    if(!rejected)throw new Exception("Second project lock accepted");
    Console.WriteLine("PASS project lock independent of runtime folder");
    using(var other=CitaviMacro.AcquireProjectLock(project+"-other")){}
    Console.WriteLine("PASS different project can acquire lock");
   }
   using(var after=CitaviMacro.AcquireProjectLock(project)){}
   Console.WriteLine("PASS project lock released after disposal");
   string request=Path.Combine(args[0],"request.xml"),claimed=request+".claimed";
   if(CitaviMacro.TryClaim(request,claimed))throw new Exception("Missing request claimed");
   Console.WriteLine("PASS cancellation before claim is benign");
   File.WriteAllText(request,"request");
   if(!CitaviMacro.TryClaim(request,claimed)||File.Exists(request)||File.ReadAllText(claimed)!="request")throw new Exception("Claim failed");
   Console.WriteLine("PASS existing request claimed once");
   File.WriteAllText(request,"second");
   bool conflict=false;try{CitaviMacro.TryClaim(request,claimed);}catch(IOException){conflict=true;}
   if(!conflict||File.ReadAllText(claimed)!="request")throw new Exception("Duplicate claim overwritten");
   Console.WriteLine("PASS claim collision preserves first command");
   Console.WriteLine("RESULT 6 lock and claim checks passed");return 0;
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
