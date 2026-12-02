using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
public static class FullUiChecks
{
 public static async Task Run(string root, Dictionary<string,Cookie[]> sessions, bool quick = false) {
  var output=Path.Combine(root,"artifacts/ui-ux/live-20261029");Directory.CreateDirectory(output);
  var start=new ProcessStartInfo(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"){UseShellExecute=false,CreateNoWindow=true};
  foreach(var arg in new[]{"--headless=new","--disable-gpu","--no-first-run","--remote-debugging-port=19228","--user-data-dir="+Path.Combine(output,"edge-profile"),"about:blank"})start.ArgumentList.Add(arg);
  using var edge=Process.Start(start)!;
  var results=new List<object>();var errors=new List<string>();
  try {
   using var http=new HttpClient();string? socketUrl=null;
   for(int i=0;i<40;i++){try{var tabs=JsonDocument.Parse(await http.GetStringAsync("http://127.0.0.1:19228/json/list"));socketUrl=tabs.RootElement.EnumerateArray().First(t=>t.GetProperty("type").GetString()=="page").GetProperty("webSocketDebuggerUrl").GetString();break;}catch{await Task.Delay(250);}}
   using var ws=new ClientWebSocket();await ws.ConnectAsync(new Uri(socketUrl!),CancellationToken.None);int seq=0;
   async Task<JsonElement> Call(string method,object? parameters=null){var id=++seq;await ws.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{id,method,@params=parameters??new{}})),WebSocketMessageType.Text,true,CancellationToken.None);
    using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));
    while(true){using var ms=new MemoryStream();var buf=new byte[65536];WebSocketReceiveResult part;do{part=await ws.ReceiveAsync(buf,deadline.Token);ms.Write(buf,0,part.Count);}while(!part.EndOfMessage);var msg=JsonDocument.Parse(ms.ToArray()).RootElement.Clone();if(msg.TryGetProperty("method",out var m)&&m.GetString()=="Runtime.exceptionThrown")errors.Add(msg.ToString());if(msg.TryGetProperty("id",out var n)&&n.GetInt32()==id){if(msg.TryGetProperty("error",out var err))throw new Exception(err.ToString());return msg.GetProperty("result").Clone();}}}
   async Task<JsonElement> Eval(string expression){var r=await Call("Runtime.evaluate",new{expression,awaitPromise=true,returnByValue=true});if(r.TryGetProperty("exceptionDetails",out var err))throw new Exception(err.ToString());return r.GetProperty("result").TryGetProperty("value",out var v)?v.Clone():default;}
   await Call("Page.enable");await Call("Runtime.enable");await Call("Network.enable");
   foreach(var role in sessions.Keys){
    await Call("Network.clearBrowserCookies");await Call("Network.setCookies",new{cookies=sessions[role].Select(c=>new{name=c.Name,value=c.Value,domain=c.Domain,path=c.Path,httpOnly=c.HttpOnly,secure=c.Secure})});
    var pages=role=="SystemAdmin"?new[]{"/Dashboard","/User","/User/Create","/Garden","/Device","/Device/Create","/AuditLogs","/Profile"}:role=="FarmManager"?new[]{"/FarmManager/Index","/FarmManager/Gardens","/FarmManager/Parcels","/FarmManager/Nodes","/FarmManager/AutoIrrigation","/FarmManager/Reports","/Profile"}:new[]{"/Farmer/Index","/Farmer/Devices","/Farmer/Alerts","/Farmer/Reports","/Profile"};
    if (quick) pages = role == "Farmer" ? new[]{"/Farmer/Index","/Farmer/Devices"} : new[]{pages[0]};
    foreach(var width in new[]{1440,390})foreach(var theme in new[]{"light","dark"})foreach(var path in pages){
     await Call("Emulation.setDeviceMetricsOverride",new{width,height=1000,deviceScaleFactor=1,mobile=width<500});
     await Call("Page.navigate",new{url="http://127.0.0.1:15197"+path});
     for(int i=0;i<80;i++){await Task.Delay(100);if((await Eval("document.readyState==='complete'")).GetBoolean())break;}
     await Eval("document.fonts.ready.then(()=>true)");await Eval($"try {{ localStorage.setItem('theme','{theme}'); }} catch {{ }}document.documentElement.dataset.theme='{theme}';true");await Task.Delay(300);
     var metrics=await Eval("({path:location.pathname,title:document.title,width:innerWidth,scroll:document.documentElement.scrollWidth,main:!!document.getElementById('main-content'),bootstrap:!!window.bootstrap,theme:document.documentElement.dataset.theme,body:document.body.innerText.slice(0,100)})");
     bool ok=metrics.GetProperty("scroll").GetInt32()<=width&&metrics.GetProperty("main").GetBoolean()&&!metrics.GetProperty("path").GetString()!.Contains("Account/");
     results.Add(new{role,width,theme,path,ok,metrics});Console.WriteLine($"UI {(ok?"PASS":"FAIL")}: {role} {width} {theme} {path} scroll={metrics.GetProperty("scroll")}");
     if(path==pages[0]||!ok||path=="/Farmer/Devices"||path=="/User/Create"){
      var shot=await Call("Page.captureScreenshot",new{format="png",captureBeyondViewport=true});await File.WriteAllBytesAsync(Path.Combine(output,$"{role}-{width}-{theme}-{path.Trim('/').Replace('/','-')}.png"),Convert.FromBase64String(shot.GetProperty("data").GetString()!));
     }
     if(width==390&&theme=="light"&&path==pages[0]){var menu=await Eval("(async()=>{document.querySelector('[data-bs-target=\"#sidebarMobileOffcanvas\"]').click();await new Promise(r=>setTimeout(r,400));let ok=document.getElementById('sidebarMobileOffcanvas').classList.contains('show');document.querySelector('#sidebarMobileOffcanvas [data-bs-dismiss]').click();return ok})()");results.Add(new{role,test="mobile menu",ok=menu.GetBoolean()});}
    }
   }
   await File.WriteAllTextAsync(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{results,errors},new JsonSerializerOptions{WriteIndented=true}));
   Console.WriteLine($"BROWSER RESULT: {results.Count} observations; {errors.Count} JavaScript exceptions; screenshots saved.");
  }finally{if(!edge.HasExited)edge.Kill(true);}
 }
}
