const assert = require('assert/strict');
const vm = require('vm');
const fs = require('fs');
const cfg = {host:'10.60.0.10',port:48371,pin:'sha256//'+'A'.repeat(43)+'=',token:'B'.repeat(43)+'='};
let message = '', children = [], invalid = false, alerts = 0;
const bridge = {
    NSApplication:{sharedApplication:{}}, NSColor:{colorWithCalibratedRedGreenBlueAlpha(){},whiteColor:{}},
    NSProcessInfo:{processInfo:{processIdentifier:41}},
    NSFileManager:{defaultManager:{removeItemAtPathError(){message='';},fileExistsAtPath(){return true;}}},
    NSData:{dataWithContentsOfFile(file){return {value:file==='status'?message:JSON.stringify(invalid?{}:cfg),isNil:()=>false};}},
    NSString:{alloc:{initWithDataEncoding:data=>data.value}},
    NSAlert:{alloc:{init:{get runModal(){alerts++;}}}},
    NSTask:{alloc:{get init(){return {isRunning:false,get launch(){this.isRunning=true;children.push(this);},
        get terminate(){this.isRunning=false;}};}}}
};
const ctx = vm.createContext({$:bridge,ObjC:{import(){},registerSubclass(){},unwrap:x=>x},
    Application:{currentApplication:()=>({chooseFile:()=>'/Pair.json'})}});
const call = code => vm.runInContext(code,ctx);
call(fs.readFileSync('work/package/Mac/Window.js','utf8'));
call("statusFile='status';directory='/Resources';headline={};detail={};address={};action={};toggle={};choose()");
assert.equal(call('headline.stringValue'),'正在连接');
assert.equal(children[0].arguments.at(-1),'41');
message='已连接'; call('refresh()'); assert.equal(call('headline.stringValue'),'已连接');
for (const network of ['同一 Wi-Fi · 校园网','Tailscale','Wi-Fi · 网络名称不可用']) {
    message='已连接\n'+network; call('refresh()'); assert.equal(call('detail.stringValue'),network);
}
message='Error: 连接失败 (curl 28)'; call('refresh()'); assert.match(call('detail.stringValue'),/网络/);
invalid=true; call('choose()'); assert.equal(alerts,1); assert.equal(children[0].isRunning,true);
call('toggleSync()'); assert.equal(call('headline.stringValue'),'已停止'); assert.equal(children[0].isRunning,false);
call('toggleSync()'); assert.equal(children.length,2); assert.equal(call('headline.stringValue'),'正在连接');
children[1].isRunning=false; call('refresh()'); assert.equal(call('headline.stringValue'),'同步已停止');
console.log('PASS: Mac UI actions for pairing, network failure, invalid file, stopping, reconnecting and worker exit');
call("win={isMiniaturized:false};sprite={};for(let i=0;i<15;i++)frames.push(i)");
function framesFor(title,live,n) {
    call("display("+JSON.stringify(title)+",'',"+live+")");
    return Array.from({length:n},()=>call("animate();sprite.image"));
}
assert.equal(new Set(framesFor('正在连接',false,12)).size,2);
assert.equal(new Set(framesFor('已连接',true,12)).size,12);
assert.deepEqual(framesFor('等待重连',false,3),[14,14,14]);
console.log('PASS: waiting, connected and disconnected sprite playback');
