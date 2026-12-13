ObjC.import('AppKit');
ObjC.import('Foundation');

const limit = 1048576;
const app = Application.currentApplication();
app.includeStandardAdditions = true;
function fromData(data) {
    return ObjC.unwrap($.NSString.alloc.initWithDataEncoding(data, $.NSUTF8StringEncoding));
}
function wifiOnRoute(host) {
    try {
        ObjC.import('CoreWLAN');
        const task = $.NSTask.alloc.init;
        const output = $.NSPipe.pipe;
        task.launchPath = '/sbin/route';
        task.arguments = ['-n','get',host];
        task.standardOutput = output;
        task.standardError = $.NSFileHandle.fileHandleWithNullDevice;
        task.launch;
        const route = fromData(output.fileHandleForReading.readDataToEndOfFile);
        task.waitUntilExit;
        const match = /^\s*interface:\s*(\S+)\s*$/m.exec(route);
        if (task.terminationStatus !== 0 || !match) return {};
        const client = $.CWWiFiClient.sharedWiFiClient;
        if (!client.interfaceNames.containsObject(match[1])) return {};
        const data = client.interfaceWithName(match[1]).ssidData;
        if (!data || data.isNil() || data.length < 1 || data.length > 32) return {wifiRoute:true};
        return {wifiRoute:true,wifiSsid:ObjC.unwrap(data.base64EncodedStringWithOptions(0))};
    } catch (error) {
        return {};
    }
}
function configuration(file) {
    const path = file || app.chooseFile({withPrompt: '请选择 Windows 导出的 ClipLink-pair.json'}).toString();
    const config = JSON.parse(fromData($.NSData.dataWithContentsOfFile(path)));
    const parts = String(config.host).split('.');
    if (parts.length !== 4 || !parts.every(x => /^\d{1,3}$/.test(x) && Number(x) <= 255) ||
        config.port !== 48371 || !/^sha256\/\/[A-Za-z0-9+/]{43}=$/.test(config.pin) ||
        !/^[A-Za-z0-9+/]{43}=$/.test(config.token)) {
        throw Error('配对文件格式不正确。请重新从 Windows 导出。');
    }
    return config;
}
function exchange(config, request) {
    const task = $.NSTask.alloc.init;
    task.launchPath = '/usr/bin/curl';
    task.arguments = ['--disable','--silent','--fail','--http1.1','--noproxy','*',
        '--max-time','5','--insecure','--pinnedpubkey',config.pin,
        '--header','Content-Type: application/json','--header','Expect:',
        '--data-binary','@-','https://' + config.host + ':' + config.port + '/sync'];
    const input = $.NSPipe.pipe;
    const output = $.NSPipe.pipe;
    task.standardInput = input;
    task.standardOutput = output;
    task.launch;
    try {
        input.fileHandleForWriting.writeData($(JSON.stringify(request)).dataUsingEncoding($.NSUTF8StringEncoding));
    } finally {
        input.fileHandleForWriting.closeFile;
    }
    const data = output.fileHandleForReading.readDataToEndOfFile;
    task.waitUntilExit;
    if (task.terminationStatus !== 0) throw Error('连接失败 (curl ' + task.terminationStatus + ')');
    const reply = JSON.parse(fromData(data));
    if (typeof reply.rev !== 'string' || !(reply.text === null || typeof reply.text === 'string')) {
        throw Error('Windows 响应异常');
    }
    return reply;
}
function run(args) {
    args = args || [];
    const statusFile = args[1];
    function publish(value) {
        if (statusFile) $(value).writeToFileAtomicallyEncodingError(statusFile,true,$.NSUTF8StringEncoding,null);
        else console.log(value);
    }
    let config;
    try { config = configuration(args[0]); }
    catch (error) { publish('配对文件无效，请重新选择。'); throw error; }
    if (statusFile) ObjC.bindFunction('getppid', ['int', []]);
    const board = $.NSPasteboard.generalPasteboard;
    let localChange = Number(board.changeCount);
    let seen = null, pending = null, message = '';
    let wifi = {}, nextNetworkCheck = 0;
    function status(value) {
        if (value !== message) publish(value);
        message = value;
    }
    function tick() {
        const count = Number(board.changeCount);
        if (count !== localChange && seen !== null) {
            const value = ObjC.unwrap(board.stringForType($.NSPasteboardTypeString));
            if (Number(board.changeCount) !== count) return;
            pending = null;
            if (typeof value === 'string' && value.indexOf('\u0000') < 0 &&
                $(value).lengthOfBytesUsingEncoding($.NSUTF8StringEncoding) <= limit) {
                pending = {text:value, id:ObjC.unwrap($.NSUUID.UUID.UUIDString)};
            }
        }
        localChange = count;
        if (Date.now() >= nextNetworkCheck) {
            wifi = wifiOnRoute(config.host);
            nextNetworkCheck = Date.now() + 5000;
        }
        const request = Object.assign({token:config.token,seen:seen},wifi);
        if (pending) {request.id = pending.id; request.text = pending.text;}
        const reply = exchange(config, request);
        if (typeof reply.text === 'string' && Number(board.changeCount) === count) {
            board.clearContents;
            if (!board.setStringForType($(reply.text), $.NSPasteboardTypeString)) {
                throw Error('写入 Mac 剪贴板失败');
            }
            localChange = Number(board.changeCount);
        }
        seen = reply.rev;
        pending = null;
        status(typeof reply.network === 'string' && reply.network ? '已连接\n'+reply.network : '已连接');
    }
    for (;;) {
        if (statusFile && $.getppid() !== Number(args[2])) return;
        let retry = false;
        try { tick(); }
        catch (error) {retry = true; status(String(error) + ' · 正在重试');}
        delay(retry ? 2 : 0.75);
    }
}
