const vm = require('vm');
const fs = require('fs');
const assert = require('assert/strict');
let iface = 'en0', hidden = false;
const task = {terminationStatus:0};
const client = {
    interfaceNames:{containsObject:name=>name==='en0'},
    interfaceWithName:name=>{
        assert.equal(name,'en0');
        return {ssidData:hidden?null:{isNil:()=>false,length:4,base64EncodedStringWithOptions:()=>'VGVzdA=='}};
    }
};
const $={
    NSTask:{alloc:{init:task}},
    NSPipe:{pipe:{fileHandleForReading:{get readDataToEndOfFile(){return '  interface: '+iface+'\n';}}}},
    CWWiFiClient:{sharedWiFiClient:client},
    NSString:{alloc:{initWithDataEncoding:data=>data}},
    NSFileHandle:{fileHandleWithNullDevice:{}}
};
const ctx=vm.createContext({$,ObjC:{import(){},unwrap:x=>x},Application:{currentApplication:()=>({})}});
vm.runInContext(fs.readFileSync('work/package/Mac/ClipLink.js','utf8'),ctx);
const probe=()=>JSON.parse(vm.runInContext("JSON.stringify(wifiOnRoute('10.0.0.1'))",ctx));
assert.deepEqual(probe(),{wifiRoute:true,wifiSsid:'VGVzdA=='});
assert.equal(task.arguments.join(' '),'-n get 10.0.0.1');
hidden=true; assert.deepEqual(probe(),{wifiRoute:true});
iface='utun4'; assert.deepEqual(probe(),{});
iface='en0'; task.terminationStatus=1; assert.deepEqual(probe(),{});
console.log('PASS: Mac route, Wi-Fi interface, hidden SSID and tunnel fallback (simulated)');
