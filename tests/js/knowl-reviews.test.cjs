const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const source=fs.readFileSync(require('node:path').join(__dirname,'../../src/KnOwl.ControlPlane.WebUI/wwwroot/js/knowl-reviews.js'),'utf8');
function page(){
 const handlers=new Map(),messages=[];
 const tabs=['request','reply'].map(part=>({dataset:{reviewSchemaTab:part},attributes:{},handlers:{},setAttribute(name,value){this.attributes[name]=value;},addEventListener(name,callback){this.handlers[name]=callback;},focus(){this.focused=true;}}));
 const frames=['request','reply'].map(part=>({dataset:{reviewSchemaUrl:'/buttermorph/payload-schema/viewer?context=review:view:'+part+':review-1&popup=true&embedded=true'},contentWindow:{part},previousElementSibling:{hidden:false},handlers:{},getAttribute(name){return this[name]||null;},addEventListener(name,callback){this.handlers[name]=callback;}}));
 const panels=frames.map((frame,index)=>({hidden:index!==0,dataset:{reviewSchemaPanel:tabs[index].dataset.reviewSchemaTab},querySelector(){return frame;}}));
 const workspace={querySelectorAll(selector){return selector==='[data-review-schema-tab]'?tabs:selector==='[data-review-schema-frame]'?frames:panels;}};
 const document={documentElement:{dataset:{knowlTheme:'dark'}},querySelector(){return workspace;},querySelectorAll(){return [];},addEventListener(name,callback){handlers.set(name,callback);}};
 const window={location:{href:'https://knowl.test/contracts/reviews/details/review-1'},ButterMorphHost:{notifyThemeMode(target,mode){messages.push({target,mode});}}};
 vm.runInNewContext(source,{document,window,navigator:{},URL});
 return{tabs,frames,panels,messages,document,handlers};
}
test('the initial review loads only the submitted request viewer',()=>{const p=page();assert.equal(new URL(p.frames[0].src).searchParams.get('context'),'review:view:request:review-1');assert.equal(p.frames[1].src,undefined);assert.equal(p.panels[1].hidden,true);});
test('the first viewer navigation includes the current theme before its load callback',()=>{const p=page();assert.equal(new URL(p.frames[0].src).searchParams.get('themeMode'),'dark');assert.equal(p.messages.length,0);});
test('selecting Reply initializes its viewer and hides Request',()=>{const p=page();p.tabs[1].handlers.click();assert.equal(new URL(p.frames[1].src).searchParams.get('context'),'review:view:reply:review-1');assert.equal(p.panels[0].hidden,true);assert.equal(p.tabs[1].attributes['aria-selected'],'true');});
test('keyboard tab navigation moves both selection and focus',()=>{const p=page();let prevented=false;p.tabs[0].handlers.keydown({key:'ArrowRight',preventDefault(){prevented=true;}});assert.equal(prevented,true);assert.equal(p.tabs[1].focused,true);assert.equal(p.tabs[0].tabIndex,-1);});
test('loaded schemas inherit the current parent theme through the public host API',()=>{const p=page();p.frames[0].handlers.load();assert.equal(p.messages[0].mode,'dark');assert.equal(p.messages[0].target,p.frames[0].contentWindow);assert.equal(p.frames[0].previousElementSibling.hidden,true);});
test('a parent theme change updates loaded viewers without initializing hidden tabs',()=>{const p=page();p.document.documentElement.dataset.knowlTheme='light';p.handlers.get('knowl:theme-change')();assert.equal(p.messages.length,1);assert.equal(p.messages[0].mode,'light');assert.equal(p.frames[1].src,undefined);});
