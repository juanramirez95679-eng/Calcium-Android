// calcium HUD — rev 3 -------------------------------------------------------
const bridge = {
  send(payload) {
    if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(payload);
    else console.log("[host-stub]", payload);
  }
};
const $ = (id) => document.getElementById(id);
const editor      = $("editor");
const highlight   = $("highlight").querySelector("code");
const gutter      = $("gutter");
const logBody     = $("log");
const attachCard  = $("attachCard");
const attachDot   = $("attachDot");
const attachState = $("attachState");
const attachMeta  = $("attachMeta");
const brandState  = $("brandState");
const brandClient = $("brandClient");
const ctxMenu     = $("ctxMenu");

// ------------------------------------------------------------------ tabs ---
document.querySelectorAll(".tab").forEach(t => t.addEventListener("click", () => {
  document.querySelectorAll(".tab").forEach(x => x.classList.remove("active"));
  document.querySelectorAll(".tab-panel").forEach(x => x.classList.remove("active"));
  t.classList.add("active");
  document.querySelector(`.tab-panel[data-panel="${t.dataset.tab}"]`).classList.add("active");
  if (t.dataset.tab === "scripts") bridge.send({ action: "listLocalScripts" });
}));

// -------------------------------------------------------------- titlebar ---
$("titleBar").addEventListener("mousedown", (e) => {
  if (e.target.closest(".win-ctl") || e.target.closest(".tabs") || e.target.closest("button")) return;
  bridge.send({ action: "dragWindow" });
});
$("btnMin").onclick   = () => bridge.send({ action: "minimize" });
$("btnMax").onclick   = () => bridge.send({ action: "maximize" });
$("btnClose").onclick = () => bridge.send({ action: "close" });
$("btnPin").onclick   = (e) => {
  e.currentTarget.classList.toggle("on");
  const on = e.currentTarget.classList.contains("on");
  $("chkTopmost").checked = on;
  bridge.send({ action: "topmost", enabled: on });
};
$("chkTopmost").addEventListener("change", e => {
  $("btnPin").classList.toggle("on", e.target.checked);
  bridge.send({ action: "topmost", enabled: e.target.checked });
});

// --------------------------------------------------------- syntax colors ---
const LUA_KW = new Set(("and break do else elseif end false for function if in local nil not or repeat return then true until while continue").split(" "));
const LUA_GL = new Set(("game workspace script shared getgenv getrenv getreg getgc hookfunction newcclosure iscclosure islclosure checkcaller getrawmetatable setrawmetatable setreadonly isreadonly hookmetamethod identifyexecutor crypt request HttpGet WebSocket readfile writefile isfile makefolder delfile cloneref fireclickdetector firetouchinterest fireproximityprompt gethui getinstances keypress mouse1click").split(" "));
function esc(s){ return s.replace(/[&<>]/g, c => c==='&'?'&amp;':c==='<'?'&lt;':'&gt;'); }
function highlightLua(src) {
  // comments / strings first, then identifiers / numbers
  return esc(src)
    .replace(/(--\[\[[\s\S]*?\]\]|--[^\n]*)/g, '<span class="tk-cmt">$1</span>')
    .replace(/(&quot;(?:\\.|[^&quot;\\])*&quot;|'(?:\\.|[^'\\])*')/g, '<span class="tk-str">$1</span>')
    .replace(/\b(\d+\.?\d*(?:e[-+]?\d+)?|0x[0-9a-fA-F]+)\b/g, '<span class="tk-num">$1</span>')
    .replace(/\b([A-Za-z_][A-Za-z0-9_]*)\b/g, (m, w) => {
      if (LUA_KW.has(w)) return `<span class="tk-kw">${w}</span>`;
      if (LUA_GL.has(w)) return `<span class="tk-g">${w}</span>`;
      return w;
    })
    .replace(/([=+\-*\/%<>~^#]+)/g, '<span class="tk-op">$1</span>');
}
function updateHighlight() {
  const text = editor.value;
  highlight.innerHTML = highlightLua(text) + "\n";
  const lines = text.split("\n").length;
  let g = "";
  for (let i = 1; i <= lines; i++) g += `<div>${i}</div>`;
  gutter.innerHTML = g;
  $("statLines").textContent = lines + " lines";
  $("statBytes").textContent = new Blob([text]).size + " bytes";
}
function syncScroll() {
  highlight.parentElement.scrollTop  = editor.scrollTop;
  highlight.parentElement.scrollLeft = editor.scrollLeft;
  gutter.scrollTop = editor.scrollTop;
}
function updateCursor() {
  const pos = editor.selectionStart;
  const before = editor.value.slice(0, pos);
  const row = before.split("\n").length;
  const col = before.length - before.lastIndexOf("\n");
  $("statCursor").textContent = row + ":" + col;
}
editor.addEventListener("input", () => { updateHighlight(); syncScroll(); });
editor.addEventListener("scroll", syncScroll);
editor.addEventListener("keyup", updateCursor);
editor.addEventListener("click", updateCursor);
editor.addEventListener("keydown", (e) => {
  if (e.key === "Tab") { e.preventDefault();
    const s = editor.selectionStart, x = editor.selectionEnd;
    editor.value = editor.value.slice(0, s) + "  " + editor.value.slice(x);
    editor.selectionStart = editor.selectionEnd = s + 2;
    updateHighlight();
  }
  if (e.key === "F5") { e.preventDefault(); execute(); }
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") { e.preventDefault();
    bridge.send({ action: "saveFile", name: $("fileName").value, content: editor.value });
  }
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "o") { e.preventDefault();
    bridge.send({ action: "openFile" });
  }
  if ((e.ctrlKey || e.metaKey) && e.key === "Enter") { e.preventDefault(); execute(); }
});
updateHighlight(); updateCursor();

// --------------------------------------------------------------- execute ---
function execute() {
  const script = editor.value;
  if (!script.trim()) { log("Nothing to execute.", "warn"); return; }
  bridge.send({ action: "execute", script });
}
$("btnRun").onclick    = execute;
$("btnClear").onclick  = () => { editor.value = ""; updateHighlight(); editor.focus(); };
$("btnOpen").onclick   = () => bridge.send({ action: "openFile" });
$("btnSave").onclick   = () => bridge.send({ action: "saveFile", name: $("fileName").value, content: editor.value });
$("btnSaveLocal").onclick = () => bridge.send({ action: "saveLocalScript", name: $("fileName").value, content: editor.value });

// --------------------------------------------------------------- rail ---
$("btnAttach").onclick  = () => bridge.send({ action: "attach" });
$("btnLaunch").onclick  = () => bridge.send({ action: "launchRoblox" });
$("btnRestart").onclick = () => bridge.send({ action: "restartRoblox" });
$("btnKill").onclick    = () => bridge.send({ action: "killRoblox" });
btnHealth.onclick  = () => bridge.send({ action: "checkInjectorHealth" });
btnDumpOffsets.onclick = () => { log("Dumping offsets...", "info"); bridge.send({ action: "dumpOffsets" }); };
$("btnClearWs").onclick = () => bridge.send({ action: "clearWorkspace" });
$("btnOpenScripts").onclick  = () => bridge.send({ action: "openFolder", target: "scripts" });
$("btnOpenAutoexec").onclick = () => bridge.send({ action: "openFolder", target: "autoexec" });

$("chkAutoAttach").addEventListener("change", (e) => bridge.send({ action: "setAutoAttach", enabled: e.target.checked }));
$("chkAutoExec").addEventListener("change",   (e) => bridge.send({ action: "setAutoExec",   enabled: e.target.checked }));

// --------------------------------------------------------------- logs ---
let logFilter = "all";
document.querySelectorAll(".log-filters .chip-btn[data-flt]").forEach(btn => btn.addEventListener("click", () => {
  document.querySelectorAll(".log-filters .chip-btn[data-flt]").forEach(x => x.classList.remove("active"));
  btn.classList.add("active"); logFilter = btn.dataset.flt;
  document.querySelectorAll(".log-line").forEach(l => {
    l.classList.toggle("hidden", logFilter !== "all" && !l.classList.contains(logFilter));
  });
}));
$("btnClearLog").onclick = () => { logBody.innerHTML = ""; };
$("btnCheckUpdate").onclick = () => bridge.send({ action: "checkUpdate" });
$("btnApplyUpdate").onclick = () => bridge.send({ action: "applyUpdate" });
function log(msg, level = "info") {
  const line = document.createElement("div");
  line.className = "log-line " + level + (logFilter !== "all" && level !== logFilter ? " hidden" : "");
  const n = new Date();
  const hh = String(n.getHours()).padStart(2,"0"), mm = String(n.getMinutes()).padStart(2,"0"), ss = String(n.getSeconds()).padStart(2,"0");
  line.innerHTML = `<span class="time">${hh}:${mm}:${ss}</span><span class="msg"></span>`;
  line.querySelector(".msg").textContent = msg;
  logBody.appendChild(line);
  logBody.scrollTop = logBody.scrollHeight;
  while (logBody.childElementCount > 500) logBody.removeChild(logBody.firstChild);
}

// --------------------------------------------------------------- splitter ---
(function initSplit() {
  const bar = $("splitterBar"), container = $("splitter");
  let dragging = false, startY = 0, startRow = 0;
  bar.addEventListener("mousedown", (e) => { dragging = true; startY = e.clientY;
    startRow = container.getBoundingClientRect().height - 220; });
  document.addEventListener("mousemove", (e) => {
    if (!dragging) return;
    const total = container.getBoundingClientRect().height;
    const rect = container.getBoundingClientRect();
    const logH = Math.max(100, Math.min(total - 120, total - (e.clientY - rect.top) - 3));
    container.style.gridTemplateRows = `1fr 6px ${logH}px`;
  });
  document.addEventListener("mouseup", () => { dragging = false; });
})();

// -------------------------------------------------------- attach UI ---
function setAttach(state, open, clients, bridge) {
  const attached = state === "attached";
  attachDot.className = "attach-dot " + (attached ? "ok" :
                        state === "attaching" ? "attach" : open ? "warn" : "");
  attachCard.classList.toggle("ok", attached);
  attachState.textContent = attached ? "Attached"
                          : state === "attaching" ? "Attaching…" : "Detached";
  attachMeta.textContent = !open ? "Roblox not running"
                        : attached && clients && clients.length
                          ? (clients.length + " client(s) · identity 8")
                        : attached ? "bridge live · waiting for a place"
                        : "Roblox running · click Attach";
  brandState.textContent = state;
  brandClient.textContent = open
    ? (clients && clients[0] ? clients[0].name : "RobloxPlayerBeta")
    : "no client";
}

// --------------------------------------------------- scripts tab render ---
function renderScripts(items) {
  const grid = $("scriptsGrid");
  const q = ($("scriptSearch").value || "").toLowerCase();
  grid.innerHTML = "";
  const filtered = items.filter(i => !q || i.name.toLowerCase().includes(q));
  if (!filtered.length) {
    grid.innerHTML = `<div class="hub-empty">scripts/ is empty. drop .luau / .lua / .txt files in the folder or create one from the editor.</div>`;
    return;
  }
  for (const it of filtered) {
    const card = document.createElement("div");
    card.className = "script-card";
    card.innerHTML = `
      <div class="name"></div>
      <div class="meta"></div>
      <div class="actions">
        <button class="run">▶ Run</button>
        <button class="open">Open</button>
        <button class="del">Delete</button>
      </div>`;
    card.querySelector(".name").textContent = it.name;
    card.querySelector(".meta").textContent = (it.size || 0) + " bytes";
    card.querySelector(".run").onclick  = () => bridge.send({ action: "readLocalScript", name: it.name, run: true });
    card.querySelector(".open").onclick = () => bridge.send({ action: "readLocalScript", name: it.name, run: false });
    card.querySelector(".del").onclick  = () => { if (confirm("Delete " + it.name + "?")) bridge.send({ action: "deleteLocalScript", name: it.name }); };
    card.addEventListener("contextmenu", (e) => showScriptMenu(e, it));
    grid.appendChild(card);
  }
}
function showScriptMenu(e, item) {
  e.preventDefault();
  ctxMenu.innerHTML = "";
  const add = (label, fn) => {
    const b = document.createElement("button"); b.className = "ctx-item"; b.textContent = label;
    b.onclick = () => { fn(); hideCtx(); }; ctxMenu.appendChild(b);
  };
  add("▶ Execute", () => bridge.send({ action: "readLocalScript", name: item.name, run: true }));
  add("Open in editor", () => bridge.send({ action: "readLocalScript", name: item.name, run: false }));
  const sep = document.createElement("div"); sep.className = "ctx-sep"; ctxMenu.appendChild(sep);
  add("Copy name", () => navigator.clipboard && navigator.clipboard.writeText(item.name));
  add("Delete", () => { if (confirm("Delete " + item.name + "?")) bridge.send({ action: "deleteLocalScript", name: item.name }); });
  ctxMenu.style.left = Math.min(e.clientX, window.innerWidth - 220) + "px";
  ctxMenu.style.top  = Math.min(e.clientY, window.innerHeight - 200) + "px";
  ctxMenu.hidden = false;
}
function hideCtx() { ctxMenu.hidden = true; }
document.addEventListener("click", hideCtx);
document.addEventListener("keydown", (e) => { if (e.key === "Escape") hideCtx(); });

$("btnRefreshScripts").onclick = () => bridge.send({ action: "listLocalScripts" });
$("scriptSearch").addEventListener("input", () => bridge.send({ action: "listLocalScripts" }));
$("btnNewScript").onclick = () => {
  $("fileName").value = "untitled.luau";
  editor.value = "";
  updateHighlight();
  document.querySelector('.tab[data-tab="editor"]').click();
  editor.focus();
};

// --------------------------------------------------- scriptblox search ---
function doHubSearch(q) {
  if (!q) return;
  bridge.send({ action: "fetchScriptBlox", requestId: String(Date.now()),
                url: `https://scriptblox.com/api/script/search?q=${encodeURIComponent(q)}&max=24` });
  $("hubGrid").innerHTML = `<div class="hub-empty">searching…</div>`;
}
$("btnHubSearch").onclick   = () => doHubSearch($("hubSearch").value.trim());
$("btnHubTrending").onclick = () => doHubSearch("trending");
$("hubSearch").addEventListener("keydown", e => { if (e.key === "Enter") doHubSearch(e.target.value.trim()); });
function renderHub(data) {
  const grid = $("hubGrid");
  grid.innerHTML = "";
  const items = (data && data.result && data.result.scripts) || [];
  if (!items.length) { grid.innerHTML = `<div class="hub-empty">no results.</div>`; return; }
  for (const it of items) {
    const card = document.createElement("div"); card.className = "hub-card";
    card.innerHTML = `
      <div class="title"></div>
      <div class="game"></div>
      <button class="load">Load into editor</button>`;
    card.querySelector(".title").textContent = it.title || "untitled";
    card.querySelector(".game").textContent  = (it.game && it.game.name) || "universal";
    card.querySelector(".load").onclick = () => {
      editor.value = (it.script || "").trim();
      updateHighlight();
      document.querySelector('.tab[data-tab="editor"]').click();
    };
    grid.appendChild(card);
  }
}

// --------------------------------------------------------- benchmark ---
const BENCH_PRELUDE = `-- calcium sUNC bench ---------------------------------------------------
local lines = {}
local function add(name, state, note) lines[#lines+1] = name.."|"..state..(note and ("|"..note) or "") end
local function try(name, fn)
    local ok, err = pcall(fn)
    if ok then add(name, "pass") else add(name, "fail", tostring(err)) end
end
local function has(n) local v=(getgenv and getgenv()[n]) or rawget(_G,n); if v~=nil then return true end local ok,r=pcall(function() return getfenv()[n] end) return ok and r~=nil end
local function anyOf(list) for _,n in ipairs(list) do if has(n) then return true end end return false end
local T = {
    {"getgenv"},{"getrenv"},{"getreg"},{"getgc"},{"hookfunction"},{"replaceclosure","clonefunction"},{"restorefunction","hookfunction"},
    {"newcclosure"},{"iscclosure","is_c_closure"},{"islclosure","is_l_closure"},{"checkcaller"},{"isexecutorclosure","checkclosure"},{"clonefunction"},
    {"getrawmetatable"},{"setrawmetatable"},{"setreadonly","make_readonly"},{"isreadonly","is_readonly"},{"hookmetamethod"},
    {"getnamecallmethod"},{"setnamecallmethod"},{"make_writeable"},{"make_readonly"},
    {"identifyexecutor","getexecutorname"},{"getexecutorname","identifyexecutor"},{"getexecutorversion"},{"cloneref"},{"compareinstances"},
    {"fireproximityprompt"},{"firetouchinterest"},{"fireclickdetector"},{"firesignal"},
    {"gethui"},{"getinstances"},{"getnilinstances"},{"getcallbackvalue"},{"getconnections"},
    {"isscriptable"},{"setscriptable"},
    {"keypress"},{"keyrelease"},{"mouse1click","mouse1press"},{"mouse1down","mouse1press"},{"mouse1up","mouse1release"},{"mouse2click","mouse2press"},{"mouse2down","mouse2press"},{"mouse2up","mouse2release"},
    {"mousescroll"},{"mousemoveabs"},{"mousemoverel"},
    {"crypt","base64_encode","base64encode"},{"base64_encode","base64encode"},{"base64_decode","base64decode"},{"base64encode","base64_encode"},{"base64decode","base64_decode"},
    {"lz4compress","lz4_compress"},{"lz4decompress","lz4_decompress"},
    {"readfile"},{"writefile"},{"appendfile"},{"isfile"},{"isfolder"},{"makefolder"},{"listfiles"},
    {"delfile"},{"delfolder"},{"loadfile"},{"dofile"},{"getcustomasset"},
    {"setclipboard","toclipboard","setrbxclipboard"},{"toclipboard","setclipboard"},{"setfpscap"},{"gethwid"},{"messagebox"},{"queue_on_teleport","queueonteleport"},{"getqueueonteleport","get_queue_on_teleport"},
    {"request","http_request"},{"http_request","request"},{"httpget","http_get","HttpGet"},{"HttpGet","httpget"},{"WebSocket"},
    {"getscripts","getrunningscripts"},{"getrunningscripts","getscripts"},{"getloadedmodules"},{"getscripthash"},{"getscriptbytecode"},{"getscriptclosure"},{"getsenv","getmenv"},{"decompile"},
    {"getthreadidentity","getidentity","getthreadcontext"},{"setthreadidentity","setidentity","setthreadcontext"},{"getidentity","getthreadidentity"},{"setidentity","setthreadidentity"},{"printidentity"},
    {"rconsoleprint","consoleprint","printconsole"},{"rconsolewarn","consolewarn"},{"rconsoleerr","consoleerr"},{"rconsoleclear","consoleclear"},{"rconsolename","consolesettitle"},{"rconsoleinput","consoleinput"},{"consoleprint","rconsoleprint","printconsole"},
    {"cache"},{"Drawing"},{"isrenderobj"},{"getrenderproperty"},{"setrenderproperty"},{"cleardrawcache"},
    {"gethiddenproperty"},{"sethiddenproperty"},{"isnetworkowner"},{"loadstring"},{"getcallingscript"},
}
for _, names in ipairs(T) do
    local label = names[1]
    try(label, function() assert(anyOf(names), label.." not defined") end)
end

-- deep checks: identity, cclosure semantics, metatable surface, filesystem round-trip
try("checkcaller/identity8", function()
    assert(getthreadidentity() == 8, "identity "..tostring(getthreadidentity()))
    assert(checkcaller() == true, "checkcaller should be true")
end)
try("newcclosure/iscclosure", function()
    local f = newcclosure(function() return 1 end)
    assert(iscclosure(f), "newcclosure result not cclosure")
end)
try("hookfunction/restorefunction", function()
    local function a() return 1 end
    local orig = hookfunction(a, function() return 2 end)
    assert(orig(), "hookfunction original call failed")
    restorefunction(a)
end)
try("hookmetamethod", function()
    local t = setmetatable({}, { __index = function() return 1 end })
    hookmetamethod(t, "__index", function() return 42 end)
    assert(t.anything == 42, "hookmetamethod did not redirect")
end)
try("filesystem round-trip", function()
    writefile("__calcium_probe.txt", "hello")
    assert(isfile("__calcium_probe.txt"), "isfile after writefile")
    local r = readfile("__calcium_probe.txt")
    assert(r == "hello", "readfile mismatch: "..tostring(r))
    delfile("__calcium_probe.txt")
end)
try("crypt base64", function()
    local s = "calcium"
    local e = crypt.base64encode(s); local d = crypt.base64decode(e)
    assert(d == s, "b64 roundtrip failed: "..tostring(d))
end)

writefile("calcium_bench.txt", table.concat(lines, "\\n"))
return true
`;
$("btnRunSunc").onclick = () => {
  log("Running sUNC test...", "info");
  bridge.send({ action:"execute", script: 'loadstring(game:HttpGet("https://raw.githubusercontent.com/HummingBird8/HummingBird8/main/sUNC.lua"))()' });
};
$("btnRunUnc").onclick = () => {
  log("Running UNC test...", "info");
  bridge.send({ action:"execute", script: 'loadstring(game:HttpGet("https://raw.githubusercontent.com/unified-naming-convention/NamingStandard/refs/heads/main/UNCCheckEnv.lua"))()' });
};
$("btnRunBench").onclick = () => {
  bridge.send({ action: "runBenchmark", script: BENCH_PRELUDE });
  log("Dispatching sUNC/UNC benchmark...", "info");
};
function renderBench(res) {
  const table = $("benchTable");
  table.innerHTML = "";
  const head = document.createElement("div"); head.className = "bench-row head";
  head.innerHTML = `<div>function</div><div>state</div>`; table.appendChild(head);
  let pass = 0, part = 0, fail = 0;
  for (const raw of res.lines || []) {
    const parts = raw.split("|");
    const name = parts[0], state = parts[1] || "fail";
    const row = document.createElement("div"); row.className = "bench-row";
    const pill = state === "pass" ? "pass" : state === "part" ? "part" : "fail";
    if (pill === "pass") pass++; else if (pill === "part") part++; else fail++;
    row.innerHTML = `<div></div><div class="pill ${pill}"></div>`;
    row.firstChild.textContent = name;
    row.lastChild.textContent  = state.toUpperCase();
    table.appendChild(row);
  }
  const total = pass + part + fail || 1;
  const score = Math.round(((pass + part * 0.5) / total) * 100);
  $("benchPass").textContent  = pass;
  $("benchPart").textContent  = part;
  $("benchFail").textContent  = fail;
  $("benchScore").textContent = score + "%";
  $("benchFill").style.width  = score + "%";
  $("ringFill").style.strokeDashoffset = String(100 - score);
  log(`Benchmark: ${pass} pass / ${part} partial / ${fail} missing — score ${score}%`,
      score >= 80 ? "ok" : score >= 50 ? "warn" : "err");
}

// ----------------------------------------------------- settings ---
$("btnWeao").onclick     = () => bridge.send({ action: "fetchWeao" });
$("btnRbxLocal").onclick = () => bridge.send({ action: "getRobloxVersion" });

// ----------------------------------------- host → hud dispatcher ---
window.chrome && window.chrome.webview && window.chrome.webview.addEventListener("message", (ev) => {
  const m = ev.data; if (!m || !m.type) return;
  switch (m.type) {
    case "log":           log(m.message, m.level || "info"); break;
    case "consoleOutput": log("[in-game] " + m.message, m.level || "info"); break;
    case "updateResult":
      $("updateStatus").textContent = !m.ok ? ("error: " + m.error)
        : m.available ? ("update: " + m.latest) : ("current: " + m.current);
      break;
    case "attachState":   setAttach(m.state, m.robloxOpen, m.clients || [], m.bridge); break;
    case "localScripts":  renderScripts(m.scripts || []); break;
    case "openFileResult":
      $("fileName").value = m.name || "script.luau";
      editor.value = m.content || "";
      updateHighlight();
      document.querySelector('.tab[data-tab="editor"]').click();
      break;
    case "weaoResult":
      $("weaoVersion").textContent = m.ok ? (JSON.stringify(m.data).slice(0, 120)) : ("error: " + m.error);
      break;
    case "robloxVersionLocal":
      $("rbxLocal").textContent = m.ok ? (m.version || m.path) : "not detected";
      break;
    case "scriptBloxResult":
      if (m.ok) renderHub(m.data); else log("ScriptBlox error: " + m.error, "err");
      break;
    case "benchmarkResults":
      if (m.ok) renderBench(m); else log("Benchmark error: " + m.error, "err");
      break;
    case "injectorHealth":
      log(`Native: ${m.xeno.exists ? "OK" : "MISSING"} (${m.xeno.size} bytes) · Roblox: ${m.robloxRunning ? "running" : "off"} · attach=${m.attachState} · clients=${m.clientCount}`,
          m.xeno.exists && m.robloxRunning ? "ok" : "warn");
      break;
  }
});

// initial boot --------------------------------------------------------
setAttach("detached", false, [], 0);
log("Calcium HUD rev 7 loaded - identity 8 - live output ready.", "ok");
setInterval(() => bridge.send({ action: "checkUpdate" }), 5 * 60 * 1000);
bridge.send({ action: "checkUpdate" });
bridge.send({ action: "setAutoAttach", enabled: $("chkAutoAttach").checked });
bridge.send({ action: "setAutoExec", enabled: $("chkAutoExec").checked });
bridge.send({ action: "getAttachState" });
bridge.send({ action: "listLocalScripts" });
bridge.send({ action: "getRobloxVersion" });
