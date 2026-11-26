using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
public static class BrowserChecks
{
    public static async Task Run(string root, bool navigationChecks = false)
    {
        var artifacts = Path.Combine(root, "artifacts/admin-qa"); Directory.CreateDirectory(artifacts);
        var info = new ProcessStartInfo(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (var arg in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--remote-debugging-port=19227", "--user-data-dir=" + Path.Combine(artifacts, "edge-profile"), "about:blank" }) info.ArgumentList.Add(arg);
        using var edge = Process.Start(info)!;
        try
        {
            using var http = new HttpClient(); JsonElement tab = default;
            for (int i = 0; i < 30; i++) { try { var tabs = JsonDocument.Parse(await http.GetStringAsync("http://127.0.0.1:19227/json/list")); tab = tabs.RootElement.EnumerateArray().First(t => t.GetProperty("type").GetString() == "page").Clone(); break; } catch { await Task.Delay(500); } }
            using var socket = new ClientWebSocket(); await socket.ConnectAsync(new Uri(tab.GetProperty("webSocketDebuggerUrl").GetString()!), CancellationToken.None);
            int id = 0; var errors = new List<string>();
            async Task<JsonElement> Call(string method, object? parameters = null)
            {
                var callId = ++id; var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id = callId, method, @params = parameters ?? new { } }));
                await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
                while (true)
                {
                    using var data = new MemoryStream(); var buffer = new byte[65536]; WebSocketReceiveResult part;
                    do { part = await socket.ReceiveAsync(buffer, CancellationToken.None); data.Write(buffer, 0, part.Count); } while (!part.EndOfMessage);
                    var message = JsonDocument.Parse(data.ToArray()).RootElement.Clone();
                    if (message.TryGetProperty("method", out var eventMethod) && eventMethod.GetString() == "Runtime.exceptionThrown") errors.Add(message.ToString());
                    if (message.TryGetProperty("id", out var responseId) && responseId.GetInt32() == callId) { if (message.TryGetProperty("error", out var error)) throw new Exception(error.ToString()); return message.GetProperty("result").Clone(); }
                }
            }
            await Call("Page.enable"); await Call("Runtime.enable"); await Call("Network.enable");
            var cookies = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(artifacts, "cookies.json"))).RootElement;
            await Call("Network.setCookies", new { cookies });
            async Task Eval(string expression) => await Call("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true });
            if (navigationChecks)
            {
                await Call("Emulation.setEmulatedMedia", new { features = new[] { new { name = "prefers-reduced-motion", value = "no-preference" } } });
                async Task<JsonElement> Value(string expression)
                {
                    var result = await Call("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true, userGesture = true });
                    if (result.TryGetProperty("exceptionDetails", out var exception)) throw new Exception(exception.ToString());
                    return result.GetProperty("result").GetProperty("value").Clone();
                }
                async Task Wait(string path)
                {
                    for (var attempt = 0; attempt < 120; attempt++)
                    {
                        try { if ((await Value($"location.pathname === '{path}' && document.readyState === 'complete'")).GetBoolean()) return; } catch { }
                        await Task.Delay(100);
                    }
                    throw new Exception("Navigation timeout: " + path);
                }
                void Pass(bool condition, string name) { if (!condition) throw new Exception("FAILED: " + name); Console.WriteLine("PASS: " + name); }
                var probe = await Call("Page.addScriptToEvaluateOnNewDocument", new { source = """
                    window.__themeProbes = [];
                    window.__badgeWidths = [];
                    window.__transitionSeen = false;
                    const observer = new MutationObserver(() => {
                        if (document.body && !window.__themeProbes.length) {
                            window.__themeProbes.push(document.documentElement.getAttribute('data-theme'));
                        }
                    });
                    observer.observe(document, { childList: true, subtree: true });
                    window.addEventListener('pagereveal', event => { window.__transitionSeen = Boolean(event.viewTransition); if (event.viewTransition) event.viewTransition.ready.catch(error => { window.__transitionSkip = error.name; }); });
                    document.addEventListener('DOMContentLoaded', () => {
                        const badge = document.getElementById('global-mqtt-badge');
                        if (badge) new ResizeObserver(entries => {
                            entries.forEach(entry => { if (entry.borderBoxSize[0].inlineSize) window.__badgeWidths.push(entry.borderBoxSize[0].inlineSize); });
                        }).observe(badge);
                    });
                    """ });
                await Call("Emulation.setDeviceMetricsOverride", new { width = 1440, height = 1000, deviceScaleFactor = 1, mobile = false });
                await Call("Page.navigate", new { url = "http://127.0.0.1:15197/Dashboard" }); await Wait("/Dashboard");
                await Value("localStorage.setItem('theme','dark');true");
                // A missing/slow bottom script must not be needed to display the correct theme.
                await Call("Network.setBlockedURLs", new { urls = new[] { "*/js/site.js*" } });
                await Call("Page.navigate", new { url = "http://127.0.0.1:15197/Device" }); await Wait("/Device");
                Pass((await Value("document.documentElement.dataset.theme === 'dark' && window.__themeProbes[0] === 'dark'")).GetBoolean(), "dark theme set before body, even when bottom script cannot load");
                Pass((await Value("getComputedStyle(document.body).backgroundColor === 'rgb(15, 23, 42)'")).GetBoolean(), "first document uses dark background");
                await Call("Network.setBlockedURLs", new { urls = Array.Empty<string>() });
                var transitions = 0;
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Value($"localStorage.setItem('theme','{theme}');true");
                    foreach (var path in new[] { "/Dashboard", "/Device", "/AuditLogs", "/User", "/Garden", "/Dashboard" })
                    {
                        await Value($"document.querySelector('.sidebar-desktop a[href=\"{path}\"]').click();true"); await Wait(path);
                        Pass((await Value($"document.documentElement.dataset.theme === '{theme}' && window.__themeProbes[0] === '{theme}'")).GetBoolean(), theme + " applied before body on " + path);
                        Pass((await Value("Math.abs(document.getElementById('global-mqtt-badge').getBoundingClientRect().width - 184) < 1")).GetBoolean(), "stable header width on " + path);
                        if ((await Value("window.__transitionSeen")).GetBoolean()) transitions++;
                    }
                }
                Console.WriteLine("Transition diagnostics: " + (await Value("JSON.stringify({motion:matchMedia('(prefers-reduced-motion: reduce)').matches,visible:document.visibilityState,support:CSS.supports('view-transition-name','root'),transition:window.__transitionSeen})")).GetString());
                Pass(transitions > 0, "native transitions occur on real sidebar link navigation");
                await Task.Delay(2500);
                Pass((await Value("new Set(window.__badgeWidths.map(Math.round)).size === 1")).GetBoolean(), "MQTT update does not resize header badge");
                Pass((await Value("!performance.getEntriesByType('resource').some(r => /fonts\\.(googleapis|gstatic)\\.com/.test(r.name))")).GetBoolean(), "no Google Fonts requests");
                Pass((await Value("document.fonts.check('400 16px Inter') && document.fonts.check('800 16px Inter')")).GetBoolean(), "local variable font loads regular and bold");
                // Back navigation should restore the selected theme as well.
                await Value("document.getElementById('darkModeToggle').click();true");
                await Value("history.back();true"); await Wait("/Garden"); await Task.Delay(150);
                Pass((await Value("document.documentElement.dataset.theme === 'light'")).GetBoolean(), "Back restores the preference changed on a later page");
                await Value("document.getElementById('darkModeToggle').click();true");
                await Call("Emulation.setDeviceMetricsOverride", new { width = 390, height = 844, deviceScaleFactor = 1, mobile = true });
                await Call("Page.navigate", new { url = "http://127.0.0.1:15197/Device" }); await Wait("/Device");
                Pass((await Value("innerWidth === 390 && document.documentElement.scrollWidth <= 390")).GetBoolean(), "mobile navigation has no page overflow");
                await Call("Emulation.setEmulatedMedia", new { features = new[] { new { name = "prefers-reduced-motion", value = "reduce" } } });
                Pass((await Value("matchMedia('(prefers-reduced-motion: reduce)').matches && getComputedStyle(document.documentElement,'::view-transition-group(root)').animationName === 'none'")).GetBoolean(), "reduced motion disables transition animation");
                await Call("Emulation.setEmulatedMedia", new { features = Array.Empty<object>() });
                var blockedStorage = await Call("Page.addScriptToEvaluateOnNewDocument", new { source = "Object.defineProperty(window,'localStorage',{get(){throw new DOMException('Storage blocked','SecurityError')}});" });
                await Call("Page.navigate", new { url = "http://127.0.0.1:15197/Dashboard" }); await Wait("/Dashboard");
                Pass((await Value("document.documentElement.dataset.theme === 'light'")).GetBoolean(), "blocked storage safely defaults to light");
                await Value("document.getElementById('darkModeToggle').click();true");
                Pass((await Value("document.documentElement.dataset.theme === 'dark'")).GetBoolean(), "theme toggle works with blocked storage");
                await Call("Page.removeScriptToEvaluateOnNewDocument", new { identifier = blockedStorage.GetProperty("identifier").GetString() });
                await Call("Page.removeScriptToEvaluateOnNewDocument", new { identifier = probe.GetProperty("identifier").GetString() });
                if (errors.Count > 0) throw new Exception("JavaScript exceptions during navigation: " + string.Join(";", errors));
                Console.WriteLine("PASS: no uncaught JavaScript exceptions during navigation checks.");
                return;
            }
            foreach (var page in new[] { ("dashboard", "/Dashboard", 1440), ("devices", "/Device", 1440), ("register", "/Device/Create", 1440), ("audit", "/AuditLogs", 1440), ("users", "/User", 1440), ("create-user", "/User/Create", 1440), ("profile", "/Profile", 1440), ("gardens", "/Garden", 1440), ("dashboard-mobile", "/Dashboard", 390), ("devices-mobile", "/Device", 390), ("dashboard-dark", "/Dashboard", 1440) })
            {
                await Call("Emulation.setDeviceMetricsOverride", new { width = page.Item3, height = 1000, deviceScaleFactor = 1, mobile = page.Item3 < 500 });
                await Call("Page.navigate", new { url = "http://127.0.0.1:15197" + page.Item2 });
                await Task.Delay(2000);
                await Eval("document.fonts.ready");
                if (page.Item1.EndsWith("dark")) await Eval("document.documentElement.setAttribute('data-theme','dark')");
                var metrics = await Call("Runtime.evaluate", new { expression = "JSON.stringify({admin:document.body.classList.contains('system-admin'),title:document.title,width:innerWidth,scroll:document.documentElement.scrollWidth,bootstrap:getComputedStyle(document.querySelector('.sidebar-desktop')).display,body:document.body.innerText.slice(0,80)})", returnByValue = true });
                Console.WriteLine(page.Item1 + ": " + metrics.GetProperty("result").GetProperty("value").GetString());
                var details = JsonDocument.Parse(metrics.GetProperty("result").GetProperty("value").GetString()!).RootElement;
                if (!details.GetProperty("admin").GetBoolean() || details.GetProperty("scroll").GetInt32() > page.Item3) throw new Exception("Wrong role or horizontal overflow on " + page.Item1);
                var screenshot = await Call("Page.captureScreenshot", new { format = "png", captureBeyondViewport = true });
                await File.WriteAllBytesAsync(Path.Combine(artifacts, page.Item1 + ".png"), Convert.FromBase64String(screenshot.GetProperty("data").GetString()!));
                if (page.Item1 == "gardens") { await Eval("document.querySelector('#createGardenModal form').addEventListener('submit',e=>e.preventDefault());document.querySelector('#createGardenModal form').dispatchEvent(new Event('submit',{cancelable:true}));"); }
            }
            if (errors.Count > 0) { await File.WriteAllLinesAsync(Path.Combine(artifacts, "browser-errors.txt"), errors); throw new Exception($"Browser raised {errors.Count} JavaScript exceptions"); }
            Console.WriteLine("PASS: 11 browser captures; no uncaught JavaScript exceptions.");
        }
        finally { if (!edge.HasExited) edge.Kill(true); }
    }
}
