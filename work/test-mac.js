const vm = require('vm');
const fs = require('fs');
const assert = require('assert/strict');
const source = fs.readFileSync('work/package/Mac/ClipLink.js','utf8');
let iteration=0, clip='existing', count=1;
const board={
    get changeCount(){return count;},
    stringForType(){return clip;},
    get clearContents(){clip=null; count++;},
    setStringForType(value){clip=value.value; count++; return true;}
};
function $(value){return {value,lengthOfBytesUsingEncoding:()=>Buffer.byteLength(value)};}
Object.assign($,{NSPasteboard:{generalPasteboard:board},NSUUID:{UUID:{UUIDString:'sample'}}});
Object.defineProperty($,'NSAutoreleasePool',{get(){throw Error('Cannot retain an autorelease pool');}});
const stop=new Error('finished');
let lastId;
const messages=[];
const ctx=vm.createContext({$,ObjC:{import(){},unwrap:v=>v},Application:{currentApplication:()=>({})},
    console:{log(message){messages.push(message);}},delay:()=>{
        if(iteration===2){assert.equal(clip,'来自 Windows 😀'); clip='来自 Mac\n第二行'; count++;}
        if(iteration===5)throw stop;
    },check:(q)=>{
        iteration++;
        assert.equal(q.wifiSsid,'VGVzdA==');
        if(iteration===1){assert.equal(q.seen,null);assert.equal(q.text,undefined);return {rev:'a',text:null,network:'同一 Wi-Fi · Test'};}
        if(iteration===2){assert.equal(q.seen,'a'); return {rev:'b',text:'来自 Windows 😀',network:'Tailscale'};}
        if(iteration===3){assert.equal(q.text,'来自 Mac\n第二行');lastId=q.id;throw Error('offline');}
        if(iteration===4){assert.equal(q.id,lastId);assert.equal(q.text,'来自 Mac\n第二行');return {rev:'c',text:null};}
        assert.equal(q.text,undefined);assert.equal(q.seen,'c');return {rev:'c',text:null};
    }});
// tick catches transient exceptions. Track assertion failures outside its retry path.
let assertion;
const check=ctx.check;
ctx.check=q=>{try{return check(q);}catch(e){if(e.code==='ERR_ASSERTION')assertion=e;throw e;}};
try {vm.runInContext(source+"\nconfiguration=()=>({token:'test'});wifiOnRoute=()=>({wifiRoute:true,wifiSsid:'VGVzdA=='});exchange=(_,q)=>check(q);run();",ctx);}
catch(e){if(e!==stop)throw e;}
if(assertion)throw assertion;
assert.equal(messages[0],'已连接\n同一 Wi-Fi · Test');
assert.equal(messages[1],'已连接\nTailscale');
assert.match(messages[2],/正在重试/);
assert.equal(messages[3],'已连接');
console.log('PASS: Mac polling logic with simulated pasteboard, Unicode, retry and echo suppression');
