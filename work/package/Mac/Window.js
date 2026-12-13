ObjC.import('AppKit');
ObjC.import('Foundation');

const app = $.NSApplication.sharedApplication;
const picker = Application.currentApplication();
picker.includeStandardAdditions = true;
let win, target, timer, worker, statusFile, directory, currentFile, currentHost;
let headline, detail, address, action, toggle;
let sprite, animationTimer, motion='idle', tick=0, lastFrame=-1;
const frames=[];
const rect = (x,y,w,h) => $.NSMakeRect(x,y,w,h);
const color = (r,g,b) => $.NSColor.colorWithCalibratedRedGreenBlueAlpha(r/255,g/255,b/255,1);
const ink = color(44,40,72), muted = color(91,82,107), pale = color(236,226,235);
function label(parent, text, frame, size, bold, tint) {
    const field = $.NSTextField.alloc.initWithFrame(frame);
    field.bezeled = false;
    field.drawsBackground = false;
    field.editable = false;
    field.selectable = false;
    field.stringValue = text;
    field.font = bold ? $.NSFont.boldSystemFontOfSize(size) : $.NSFont.systemFontOfSize(size);
    field.textColor = tint;
    parent.addSubview(field);
    return field;
}
function button(parent, title, frame, selector) {
    const b = $.NSButton.alloc.initWithFrame(frame);
    b.title = title;
    b.bezelStyle = 1;
    b.target = target;
    b.action = selector;
    parent.addSubview(b);
    return b;
}
function display(title, hint, live) {
    const next=live?'live':title==='正在连接' || title==='等待配对'?'idle':'off';
    if(next!==motion){motion=next; tick=0;}
    headline.stringValue = title;
    headline.textColor = live ? color(158,239,208) : $.NSColor.whiteColor;
    detail.stringValue = hint;
    detail.toolTip = hint;
}
function animate() {
    if(!sprite || win.isMiniaturized) return;
    const index=motion==='live'?2+tick:motion==='off'?14:Math.floor(tick/6);
    if(index!==lastFrame){sprite.image=frames[index];lastFrame=index;}
    tick=(tick+1)%12;
}
function readStatus() {
    if (!$.NSFileManager.defaultManager.fileExistsAtPath(statusFile)) return '';
    const data = $.NSData.dataWithContentsOfFile(statusFile);
    if (!data || data.isNil()) return '';
    return ObjC.unwrap($.NSString.alloc.initWithDataEncoding(data,$.NSUTF8StringEncoding)) || '';
}
function stop() {
    if (worker && worker.isRunning) {
        worker.terminate;
        worker.waitUntilExit;
    }
    worker = null;
    $.NSFileManager.defaultManager.removeItemAtPathError(statusFile,null);
}
function start() {
    stop();
    const child = $.NSTask.alloc.init;
    child.launchPath = '/usr/bin/osascript';
    child.arguments = ['-l','JavaScript',directory+'/ClipLink.js',currentFile,statusFile,
        String($.NSProcessInfo.processInfo.processIdentifier)];
    try {
        child.launch;
        worker = child;
        display('正在连接','正在联系配对的 Windows 设备…',false);
        toggle.title = '停止同步';
    } catch (e) {
        display('启动失败','请重新打开 ClipLink 后再试。',false);
        toggle.title = '重新连接';
    }
    toggle.enabled = true;
}
function choose() {
    let file;
    try { file = picker.chooseFile({withPrompt:'选择 Windows 导出的配对文件'}).toString(); }
    catch (e) { return; }
    try {
        const raw = $.NSData.dataWithContentsOfFile(file);
        const cfg = JSON.parse(ObjC.unwrap($.NSString.alloc.initWithDataEncoding(raw,$.NSUTF8StringEncoding)));
        if (typeof cfg.host !== 'string' || cfg.port !== 48371 ||
            !cfg.host.split('.').every(s => /^\d{1,3}$/.test(s) && Number(s)<=255) ||
            cfg.host.split('.').length !== 4 || !/^sha256\/\/[A-Za-z0-9+/]{43}=$/.test(cfg.pin) ||
            !/^[A-Za-z0-9+/]{43}=$/.test(cfg.token)) throw Error();
        currentHost = cfg.host;
    } catch(e) {
        const alert = $.NSAlert.alloc.init;
        alert.messageText = '无法读取配对文件';
        alert.informativeText = '请选择 Windows 端导出的 ClipLink 配对文件。';
        alert.runModal;
        return;
    }
    currentFile = file;
    address.stringValue = currentHost + '  ·  48371';
    action.title = '更换配对文件…';
    start();
}
function toggleSync() {
    if (worker && worker.isRunning) {
        stop();
        display('已停止','点击重新连接可继续同步。',false);
        toggle.title = '重新连接';
    } else if (currentFile) start();
}
function refresh() {
    if (!worker) return;
    const text = readStatus();
    if (!worker.isRunning) {
        stop();
        display('同步已停止',text.indexOf('配对文件')>=0?'请重新选择 Windows 导出的配对文件。':'可重新连接，或更换配对文件。',false);
        toggle.title = '重新连接';
    } else if (text.indexOf('已连接')===0) {
        const path = text.startsWith('已连接\n') ? text.slice(4) : '';
        display('已连接',path || '在任一设备复制文本，即可在另一端粘贴。',true);
    } else if (text) {
        const code = /curl (\d+)/.exec(text);
        let hint = '正在重试，请检查 Windows 端是否已打开。';
        if (code && ['7','28'].includes(code[1])) hint = '正在重试，请确认设备之间的网络可互访。';
        if (code && ['22','90'].includes(code[1])) hint = '请从 Windows 重新导出并选择配对文件。';
        display('等待重连',hint,false);
    }
}
ObjC.registerSubclass({
    name:'ClipLinkWindowActions',superclass:'NSObject',protocols:['NSWindowDelegate','NSApplicationDelegate'],
    methods:{
        'choose:':{types:['void',['id']],implementation:choose},
        'toggle:':{types:['void',['id']],implementation:toggleSync},
        'refresh:':{types:['void',['id']],implementation:refresh},
        'animate:':{types:['void',['id']],implementation:animate},
        'windowWillClose:':{types:['void',['id']],implementation:function(){timer.invalidate; animationTimer.invalidate; stop(); app.terminate(null);}},
        'applicationWillTerminate:':{types:['void',['id']],implementation:function(){stop();}}
    }
});
function run(args) {
    directory = args[0];
    statusFile = ObjC.unwrap($.NSTemporaryDirectory()) + '/ClipLink-' + ObjC.unwrap($.NSUUID.UUID.UUIDString);
    target = $.ClipLinkWindowActions.alloc.init;
    app.setActivationPolicy(0);
    app.delegate = target;
    const menu = $.NSMenu.alloc.initWithTitle('ClipLink');
    const root = $.NSMenuItem.alloc.initWithTitleActionKeyEquivalent('ClipLink',null,'');
    const actions = $.NSMenu.alloc.initWithTitle('ClipLink');
    actions.addItemWithTitleActionKeyEquivalent('退出 ClipLink','terminate:','q');
    root.submenu = actions;
    menu.addItem(root);
    app.mainMenu = menu;
    win = $.NSWindow.alloc.initWithContentRectStyleMaskBackingDefer(rect(0,0,672,454),7,2,false);
    win.title = 'ClipLink';
    win.delegate = target;
    win.releasedWhenClosed = false;
    win.backgroundColor = color(249,245,237);
    const view = win.contentView;
    const hero = $.NSView.alloc.initWithFrame(rect(0,202,672,252));
    view.addSubview(hero);
    const art = $.NSImageView.alloc.initWithFrame(rect(0,0,672,252));
    art.image = $.NSImage.alloc.initWithContentsOfFile(directory+'/hero.png');
    art.imageScaling = 1;
    hero.addSubview(art);
    for(const [mode,count] of [['idle',2],['live',12],['off',1]]) {
        for(let i=0;i<count;i++) frames.push($.NSImage.alloc.initWithContentsOfFile(directory+'/'+mode+'-'+i+'.png'));
    }
    sprite=$.NSImageView.alloc.initWithFrame(rect(376,26,280,146));
    sprite.imageScaling=1; hero.addSubview(sprite); animate();
    const platform = label(hero,'macOS',rect(510,207,130,26),14,false,pale);
    platform.alignment = 2;
    label(hero,'剪贴板同步',rect(32,146,260,27),14,false,color(255,221,168));
    headline = label(hero,'等待配对',rect(28,73,370,69),48,true,$.NSColor.whiteColor);
    detail = label(hero,'选择配对文件，连接你的 Windows 设备。',rect(32,14,341,62),15,false,pale);
    label(view,'设备配对',rect(32,145,350,37),22,true,ink);
    address = label(view,'请选择 Windows 导出的配对文件。',rect(32,113,557,30),15,false,muted);
    action = button(view,'选择配对文件…',rect(401,62,245,46),'choose:');
    action.bezelStyle = 6;
    action.bezelColor = color(69,59,115);
    toggle = button(view,'停止同步',rect(26,62,144,46),'toggle:');
    toggle.enabled = false;
    const divider = $.NSView.alloc.initWithFrame(rect(32,52,608,1));
    divider.wantsLayer = true;
    divider.layer.backgroundColor = color(218,205,222).CGColor;
    view.addSubview(divider);
    label(view,'关闭窗口即可停止共享。',rect(32,12,600,25),13,false,muted);
    timer = $.NSTimer.scheduledTimerWithTimeIntervalTargetSelectorUserInfoRepeats(0.6,target,'refresh:',null,true);
    animationTimer = $.NSTimer.scheduledTimerWithTimeIntervalTargetSelectorUserInfoRepeats(0.18,target,'animate:',null,true);
    win.center;
    win.makeKeyAndOrderFront(null);
    app.activateIgnoringOtherApps(true);
    app.run;
}
