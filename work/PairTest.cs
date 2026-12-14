using System;
using ClipLink;
using System.Net;
using System.Net.Sockets;
using System.Threading;
class PairTest {
 static void Main(){try{Run();}catch(Exception err){for(;err!=null;err=err.InnerException)Console.WriteLine(err.GetType().Name+" "+err.Message+" "+err.StackTrace);Environment.Exit(1);}}
 static void Run(){
  using(var id=Identity.Load("work/test-identity")){
   var listener=new TcpListener(IPAddress.Loopback,0); listener.Start();
   var p=new Pair {host="127.0.0.1",port=((IPEndPoint)listener.LocalEndpoint).Port,pin=id.Pin,token=id.Token};
   uint a=0,b=0; string left="old host",right="old guest";
   var server=new SyncState(()=>a,()=>left,v=>{a++;left=v;});
   var guest=new Guest(()=>b,()=>right,v=>{b++;right=v;});
   var worker=new Thread(()=>{while(true){try{Wire.Serve(listener.AcceptTcpClient(),id,server.Sync);}catch(Exception){if(!listener.Server.IsBound)return;}}});
   worker.IsBackground=true;worker.Start();
   Action sync=()=>guest.Accept(p.Exchange(guest.Prepare()));
   sync();if(right!="old guest"||left!="old host")throw new Exception("baseline");
   a++;left="Windows A 中文😀\n123";sync();if(right!=left)throw new Exception("receive");
   b++;right="Windows B 回传";sync();if(left!=right)throw new Exception("send");
   b++;right="retry";p.Exchange(guest.Prepare());var count=a;sync();if(a!=count)throw new Exception("duplicate");
   a++;left="incoming";var reply=p.Exchange(guest.Prepare());b++;right="new copy";guest.Accept(reply);sync();if(left!="new copy")throw new Exception("race");
   b++;right=new string('a',1048576);sync();if(left!=right)throw new Exception("limit");
   p.pin="wrong";try{sync();throw new Exception("bad pin accepted");}catch(WebException){}
   Console.WriteLine("PASS Windows peers: TLS, bidirectional text, initial baseline, retry, race, 1 MiB, wrong pin");
  }
 }
}
