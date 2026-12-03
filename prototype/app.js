"use strict";
const $ = selector => document.querySelector(selector);
const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const paths = {
  library:"M3 5h7l2 2h9v13H3z M6 10h12",drive:"M4 5h16l2 12v2H2v-2z M3 15h18 M16 17h2",
  plus:"M12 5v14 M5 12h14",heart:"M20.6 4.8c-2.6-2.3-6.3-1.5-8.6 1.2C9.7 3.3 6 2.5 3.4 4.8c-3.2 2.8-2.3 6.6.2 9.2L12 22l8.4-8c2.5-2.6 3.4-6.4.2-9.2z",
  recent:"M12 3a9 9 0 1 0 9 9 9 9 0 0 0-9-9z M12 7v5l3 2",trash:"M3 6h18 M9 6V3h6v3 M6 6l1 15h10l1-15 M10 10v7 M14 10v7",
  sliders:"M4 7h7 M15 7h5 M4 17h3 M11 17h9 M11 4v6 M8 14v6",open:"M3 7V5h7l2 2h7v3 M3 10h19l-4 10H3z",
  menu:"M3 6h18 M3 12h18 M3 18h18",search:"M10 3a7 7 0 1 0 0 14 7 7 0 0 0 0-14z M15 15l6 6",
  "check-box":"M20 12v8H4V4h12 M8 10l4 4 9-10",grid:"M3 3h7v7H3z M14 3h7v7h-7z M3 14h7v7H3z M14 14h7v7h-7z",
  dense:"M3 3h4v4H3z M10 3h4v4h-4z M17 3h4v4h-4z M3 10h4v4H3z M10 10h4v4h-4z M17 10h4v4h-4z M3 17h4v4H3z M10 17h4v4h-4z M17 17h4v4h-4z",
  left:"M15 5l-7 7 7 7",right:"M9 5l7 7-7 7",back:"M10 5l-7 7 7 7 M4 12h17",
  check:"M4 12l5 5L20 6",more:"M4 12h1 M11.5 12h1 M19 12h1",x:"M5 5l14 14 M19 5L5 19"
};
function icon(name){return '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="'+paths[name]+'"/></svg>';}
document.querySelectorAll("[data-icon]").forEach(el=>el.innerHTML=icon(el.dataset.icon));
const KEY="frameshelf.prototype.v1", favorites="favorites", rootView="recent", trash="trash";
const samples=["山野来信","暮色町屋","赤沙与风","冰川深处","午后的工作室","云影之间","海岛航线","雨夜霓虹","林间晨光"];
const exampleRoot="E:\\WORKSPACE\\ComfyUI\\ComfyUI-aki-v3.2\\ComfyUI\\output";
function initial(){
  const now=new Date();now.setHours(10,32,0,0);
  const photos=samples.map((name,i)=>({id:"demo-"+(i+1),name:name+".jpg",src:"art/study-"+(i+1)+".jpg",width:512,height:[341,342,341][Math.floor(i/3)],added:now.getTime()-(i>=6?86400000:0)-i*96000,favorite:[0,3,5].includes(i),dir:exampleRoot,trashed:false}));
  return {photos,albums:[{id:"a-land",name:"壁纸",ids:["demo-1","demo-6"]},{id:"a-study",name:"绘画参考",ids:["demo-1","demo-4"]}],targets:["E:\\Pictures\\壁纸","E:\\Pictures\\绘画参考"],page:rootView,density:"large",scroll:{},lastImage:null};
}
let state=initial();
try{const saved=JSON.parse(localStorage.getItem(KEY));if(saved&&Array.isArray(saved.photos)&&Array.isArray(saved.albums)) state={...state,...saved};}catch{}
const chosen=new Set(), blobs=new Map(),temporary=new Map();
let selecting=false, anchor=null, query="", visible=[], sequence=[], current=-1, tempView=false, focusBefore=null, zoom=1, panX=0, panY=0, drag=null, toastTimer, dialogSave,menuActions=[],menuOrigin=null,relinkId=null,scrollTimer;
const byId=id=>state.photos.find(p=>p.id===id)||temporary.get(id);
const albumsFor=id=>state.albums.filter(a=>a.ids.includes(id));
const source=p=>p?.src||blobs.get(p?.id)||"";
const getAlbum=()=>state.albums.find(a=>a.id===state.page);
const title=()=>({recent:"最近添加",favorites:"我的收藏",trash:"回收站"}[state.page]||getAlbum()?.name||"最近添加");
function save(){try{localStorage.setItem(KEY,JSON.stringify(state));}catch{toast("浏览器存储不可用，本次更改仅在当前页面有效");}}
function toast(message){const el=$("#toast");el.textContent=message;el.hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>el.hidden=true,2550);}
function openBlobStore(){
  return new Promise((resolve,reject)=>{let r;try{r=indexedDB.open("frameshelf-prototype",1);}catch(error){reject(error);return;}
    r.onupgradeneeded=()=>r.result.createObjectStore("images");r.onsuccess=()=>resolve(r.result);r.onerror=()=>reject(r.error);});
}
const database=openBlobStore().catch(()=>null);
async function blobStore(mode,callback){
  const db=await database;if(!db)throw Error("浏览器不允许保存本地图片");
  return new Promise((resolve,reject)=>{const tx=db.transaction("images",mode);callback(tx.objectStore("images"));tx.oncomplete=resolve;tx.onerror=()=>reject(tx.error);tx.onabort=()=>reject(tx.error);});
}
async function restoreBlobs(){
  try{await blobStore("readonly",store=>state.photos.filter(p=>!p.src).forEach(p=>{
    const r=store.get(p.id);r.onsuccess=()=>{if(r.result)blobs.set(p.id,URL.createObjectURL(r.result));};
  }));}catch{}
}
function navButton(id,label,count,glyph){
  const currentPage=id===state.page;
  return '<button class="nav-btn '+(currentPage?"active":"")+'" data-page="'+esc(id)+'" '+(currentPage?'aria-current="page"':'')+'>'+
    (glyph?'<span>'+icon(glyph)+'</span>':'<span class="album-mark" aria-hidden="true"></span>')+
    '<span>'+esc(label)+'</span><small>'+count+'</small></button>';
}
function renderNav(){
  const live=state.photos.filter(p=>!p.trashed), ids=new Set(live.map(p=>p.id));
  $("#primary").innerHTML=navButton(rootView,"最近添加",live.length,"recent")+navButton(favorites,"我的收藏",live.filter(p=>p.favorite).length,"heart");
  $("#albums").innerHTML=state.albums.map(a=>navButton(a.id,a.name,a.ids.filter(id=>ids.has(id)).length)).join("");
  $("#trash-count").textContent=state.photos.length-live.length||"";
  $('[data-act="trash-view"]').classList.toggle("active",state.page===trash);
  $("#page-title").textContent=$("#crumb").textContent=title();document.title=title()+" · 帧集";
}
function collection(){return state.photos.filter(p=>state.page===trash?p.trashed:!p.trashed&&(state.page===rootView||(state.page===favorites?p.favorite:getAlbum()?.ids.includes(p.id)))).sort((a,b)=>b.added-a.added);}
function dayLabel(ts){const date=new Date(ts),today=new Date(),yesterday=new Date();yesterday.setDate(today.getDate()-1);
  const full=date.toLocaleDateString("zh-CN",{month:"long",day:"numeric"});
  return [date.toDateString()===today.toDateString()?"今天":date.toDateString()===yesterday.toDateString()?"昨天":full,full];}
const ext=p=>p.name.split(".").pop().toUpperCase();
const dimensions=p=>p.width&&p.height?p.width+" × "+p.height:"";
function card(p){
  const url=source(p),picked=chosen.has(p.id);
  return '<article class="card '+(picked?"chosen":"")+'" data-id="'+esc(p.id)+'"><button class="tile-open" data-act="open" aria-label="打开 '+esc(p.name)+'">'+
    '<span class="mat">'+(url?'<img loading="lazy" draggable="false" src="'+esc(url)+'" alt="">':'<span class="blank">待重新定位</span>')+'</span>'+
    '<span class="label-row"><span>'+esc(p.name.slice(0,p.name.lastIndexOf("."))||p.name)+'</span></span><span class="meta">'+esc(ext(p))+(dimensions(p)?" · "+dimensions(p):"")+'</span></button>'+
    '<div class="card-actions">'+(state.page!==trash?'<button data-act="favorite" class="overlay-btn '+(p.favorite?"saved":"")+'" aria-label="'+(p.favorite?"取消收藏":"加入收藏")+'" title="'+(p.favorite?"取消收藏":"加入收藏")+'">'+icon("heart")+'</button>':'')+
    '<button aria-label="图片操作" data-act="photo-menu" class="overlay-btn" title="图片操作">'+icon("more")+'</button></div>'+
    '<button class="pick '+(picked?"checked":"")+'" data-act="pick" tabindex="'+(selecting?0:-1)+'" aria-label="选择 '+esc(p.name)+'" aria-pressed="'+picked+'">'+icon("check")+'</button></article>';
}
function render(){
  if(![rootView,favorites,trash].includes(state.page)&&!getAlbum())state.page=rootView;
  const all=collection();visible=all.filter(p=>p.name.toLocaleLowerCase().includes(query.toLocaleLowerCase()));
  renderNav();$("#summary").textContent=(query?"找到 "+visible.length+" 张，共 "+all.length+" 张":all.length+" 张图片")+(state.page===rootView?"  ·  按添加日期排列":"");
  $("#main").classList.toggle("compact",state.density==="compact");
  document.querySelectorAll(".density button").forEach(b=>{b.classList.toggle("on",b.dataset.act===state.density);b.setAttribute("aria-pressed",b.dataset.act===state.density);});
  const groups=new Map();visible.forEach(p=>{const k=new Date(p.added).toDateString();if(!groups.has(k))groups.set(k,[]);groups.get(k).push(p);});
  $("#gallery").innerHTML=[...groups.values()].map(list=>{const [name,date]=dayLabel(list[0].added);
    return '<section class="group"><div class="day"><h2>'+esc(name)+'</h2><span>'+esc(name===date?list.length+" 张":date+" · "+list.length+" 张")+'</span></div><div class="tiles">'+list.map(card).join("")+'</div></section>';}).join("")||
    '<div class="blank"><strong>'+esc(query?"没有匹配的图片":state.page===favorites?"还没有收藏的图片":state.page===trash?"回收站为空":"这里还没有图片")+'</strong>'+esc(query?"试试文件名中的其他文字。":state.page===favorites?"在图片上点爱心，即可在这里找到它。":getAlbum()?"在图片的操作菜单中选择「加入收藏夹」。":state.page===rootView?"使用「添加到图库」选择图片或目录。":"")+'</div>';
  selectionUI();
}
function selectionUI(){
  const bar=$("#selection-bar");bar.hidden=!selecting;$("#main").classList.toggle("selecting",selecting);
  $('[data-act="select"]').setAttribute("aria-pressed",selecting);
  $("#gallery").querySelectorAll(".card").forEach(node=>{const selected=chosen.has(node.dataset.id);node.classList.toggle("chosen",selected);const pick=node.querySelector(".pick");pick.classList.toggle("checked",selected);pick.tabIndex=selecting?0:-1;pick.setAttribute("aria-pressed",selected);});
  const actions=state.page===trash?[["还原","restore"]]:[["加入收藏夹","group"],["移动到…","move"],["移到回收站","delete"]];
  bar.innerHTML='<b>已选 '+chosen.size+' 张</b><button data-act="all">全选</button>'+actions.map(([label,a])=>'<button data-act="'+a+'" '+(!chosen.size?"disabled":"")+'>'+label+'</button>').join("")+'<button data-act="cancel-select">完成</button>';
}
function navigate(id){
  clearTimeout(scrollTimer);state.scroll[state.page]=$("#gallery").scrollTop;state.page=id;state.lastImage=null;query="";$("#search").value="";chosen.clear();selecting=false;anchor=null;closeNav();render();$("#gallery").scrollTop=state.scroll[id]||0;save();
}
function pick(id,range=false){selecting=true;
  if(range&&anchor&&visible.some(p=>p.id===anchor)){const a=visible.findIndex(p=>p.id===anchor),b=visible.findIndex(p=>p.id===id);visible.slice(Math.min(a,b),Math.max(a,b)+1).forEach(p=>chosen.add(p.id));}
  else{if(chosen.has(id))chosen.delete(id);else chosen.add(id);anchor=id;}selectionUI();
}
function clearSelection(){selecting=false;chosen.clear();anchor=null;selectionUI();}
function closeNav(){$("#shell").classList.remove("nav-open");$("#scrim").hidden=true;}
function closeMenu(restore=false){const wasOpen=!$("#menu").hidden;$("#menu").hidden=true;menuActions=[];if(wasOpen&&restore&&menuOrigin?.isConnected)menuOrigin.focus();}
function menuAt(items,x,y,origin){
  closeMenu();menuOrigin=origin||document.activeElement;menuActions=items.map(item=>item[1]);const el=$("#menu");
  el.innerHTML=items.map(([label],i)=>'<button role="menuitem" data-command="'+i+'">'+esc(label)+'</button>').join("");el.hidden=false;
  el.style.left=Math.max(6,Math.min(x,innerWidth-el.offsetWidth-7))+"px";el.style.top=Math.max(6,Math.min(y,innerHeight-el.offsetHeight-7))+"px";el.firstElementChild?.focus();
}
function menuUnder(button,items){const r=button.getBoundingClientRect();menuAt(items,r.left,r.bottom+4,button);}
function modal(titleText,body,submit,action,focusSelector){
  closeMenu();const dlg=$("#dialog");if(dlg.open)dlg.close();$("#dialog-title").textContent=titleText;$("#dialog-body").innerHTML=body;
  $("#dialog-foot").innerHTML=submit?'<button type="button" class="quiet" data-act="dialog-close">取消</button><button class="primary" type="submit">'+esc(submit)+'</button>':'<button type="button" class="primary" data-act="dialog-close">完成</button>';
  dialogSave=action;dlg.showModal();(focusSelector?$(focusSelector):dlg.querySelector("footer button:last-child"))?.focus();
}
$("#dialog-form").addEventListener("submit",e=>{e.preventDefault();if(!dialogSave||dialogSave()!==false)$("#dialog").close();});
function newAlbum(onCreate){modal("新建收藏夹",'<label for="album-name">收藏夹名称</label><input id="album-name" type="text" maxlength="60" required autocomplete="off">',"创建",()=>{
  const name=$("#album-name").value.trim();if(!name||state.albums.some(a=>a.name===name)){toast("请输入一个尚未使用的收藏夹名称");return false;}
  const a={id:uid(),name,ids:[]};state.albums.push(a);if(onCreate)onCreate(a);save();render();toast("已创建「"+name+"」");},"#album-name");}
function groupsDialog(ids){
  if(!ids.length)return;
  if(!state.albums.length){newAlbum(a=>assignGroup(a,ids));return;}
  modal("加入收藏夹",'<p>为选中的 '+ids.length+' 张图片选择收藏夹。</p>'+state.albums.map(a=>'<label><input type="checkbox" value="'+esc(a.id)+'">'+esc(a.name)+'</label>').join(""),"加入",()=>{
    const checked=[...$("#dialog-body").querySelectorAll(":checked")];if(!checked.length){toast("请选择收藏夹");return false;}
    checked.forEach(input=>assignGroup(state.albums.find(a=>a.id===input.value),ids));save();render();toast("已加入收藏夹");
  });
}
function assignGroup(album,ids){ids.forEach(id=>{const p=byId(id);if(!p)return;p.favorite=true;if(!album.ids.includes(id))album.ids.push(id);});}
function removeGroup(ids){const a=getAlbum();if(!a)return;a.ids=a.ids.filter(id=>!ids.includes(id));clearSelection();save();render();toast("已从此收藏夹移除");}
function moveDialog(ids){
  modal("移动 "+ids.length+" 张图片",'<p>原型只更新图库中的位置记录。</p><label for="target">目标目录</label><input id="target" type="text" required placeholder="例如 E:\\Pictures\\壁纸"><p>最近使用</p><div class="chips">'+state.targets.map(d=>'<button type="button" data-dest="'+esc(d)+'">'+esc(d)+'</button>').join("")+'</div>',"移动",()=>{
    const dest=$("#target").value.trim();if(!dest)return false;ids.forEach(id=>byId(id).dir=dest);state.targets=[dest,...state.targets.filter(d=>d!==dest)].slice(0,5);save();render();toast("已更新 "+ids.length+" 张图片的演示位置");
  },"#target");
}
function trashDialog(ids){modal("移到原型回收站？",'<p>选中的 '+ids.length+' 张图片可以在左侧「回收站」还原。磁盘上的文件会保留。</p>',"移到回收站",()=>{
  ids.forEach(id=>byId(id).trashed=true);clearSelection();save();render();toast("已移到原型回收站");
});}
function restore(ids){ids.forEach(id=>byId(id).trashed=false);clearSelection();save();render();toast("图片已还原");}
function info(p){modal("图片信息",'<p>'+esc(p.name)+'</p><label>当前记录的位置</label><code class="path-chip">'+esc(p.dir||"临时预览")+'</code><p>'+esc(ext(p)+" · "+(dimensions(p)||"尺寸读取中"))+'</p><p>首次添加　'+esc(new Date(p.added).toLocaleString("zh-CN"))+'</p><p>收藏夹　'+esc(albumsFor(p.id).map(a=>a.name).join("、")||"无")+'</p>');}
function pictureMenu(p,x,y,origin){const ids=selecting&&chosen.has(p.id)?[...chosen]:[p.id];
  const items=state.page===trash?[["还原",()=>restore(ids)]]:[
    ["打开大图",()=>openViewer(visible.map(v=>v.id),p.id,false)],
    [p.favorite?"取消收藏":"加入收藏",()=>favorite(p)],
    ["加入收藏夹…",()=>groupsDialog(ids)],...(getAlbum()?[["从此收藏夹移除",()=>removeGroup(ids)]]:[]),
    ["移动到…",()=>moveDialog(ids)],["移到回收站…",()=>trashDialog(ids)]];
  items.push(["图片信息",()=>info(p)]);if(!source(p))items.push(["重新定位图片…",()=>{relinkId=p.id;$("#pick-files").click();}]);menuAt(items,x,y,origin);
}
function settings(){
  const dirs=[...new Set(state.photos.map(p=>p.dir).filter(Boolean))];
  modal("图库设置",'<label>外观</label><p>跟随 Windows 或浏览器的深浅色设置。</p><label>图库中的位置</label>'+dirs.map(d=>'<code class="path-chip">'+esc(d)+'</code>').join("")+'<p>演示图库和收藏保存在当前浏览器。本地图片由你手动选择，网页不会持续扫描磁盘。</p>');
}
const uid=()=>globalThis.crypto?.randomUUID?.()||Date.now().toString(36)+"-"+Math.random().toString(36).slice(2);
const tempFiles=new Map();
async function persistFile(id,file){try{await blobStore("readwrite",s=>s.put(file,id));return true;}catch{return false;}}
async function favorite(p){
  if(!p)return;
  if(temporary.has(p.id)){
    const file=tempFiles.get(p.id);const kept=await persistFile(p.id,file);temporary.delete(p.id);tempFiles.delete(p.id);
    p.added=Date.now();state.photos.push(p);p.favorite=true;if(!kept)toast("本次已收藏，浏览器未能保存原图");
  }else{p.favorite=!p.favorite;if(!p.favorite)state.albums.forEach(a=>a.ids=a.ids.filter(id=>id!==p.id));}
  save();render();if(current!==-1)updateViewerHeader();else toast(p.favorite?"已加入我的收藏":"已取消收藏");
}
function dimensionsOf(url){return new Promise(resolve=>{const im=new Image();im.onload=()=>resolve([im.naturalWidth,im.naturalHeight]);im.onerror=()=>resolve([0,0]);im.src=url;});}
async function receive(files,mode){
  const picked=Array.from(files).filter(f=>/\.(png|jpe?g|webp)$/i.test(f.name));
  if(!picked.length){toast("请选择 PNG、JPEG 或 WebP 图片");return;}
  if(relinkId){const id=relinkId;relinkId=null;const p=byId(id),file=picked[0];const url=URL.createObjectURL(file);
    const [w,h]=await dimensionsOf(url);if(!w){URL.revokeObjectURL(url);toast("图片读取失败");return;}
    const old=blobs.get(id);if(old)URL.revokeObjectURL(old);blobs.set(id,url);p.src=null;p.name=file.name;p.width=w;p.height=h;
    await persistFile(id,file);save();render();if(current!==-1)showCurrent();return;}
  const batch=[],baseTime=Date.now();let lost=false,skipped=0;
  for(const [index,file] of picked.entries()){
    const fingerprint=[file.webkitRelativePath||file.name,file.size,file.lastModified].join("|");
    const old=state.photos.find(p=>p.fingerprint===fingerprint);
    if(old){if(mode==="temp"&&!old.trashed)batch.push(old.id);else skipped++;continue;}
    const url=URL.createObjectURL(file),[w,h]=await dimensionsOf(url);
    if(!w){URL.revokeObjectURL(url);skipped++;continue;}
    const id=uid(), path=file.webkitRelativePath||"";
    const p={id,name:file.name,width:w,height:h,added:baseTime-index,favorite:false,dir:path?path.substring(0,path.lastIndexOf("/")):"手动选择",fingerprint,trashed:false};
    blobs.set(id,url);batch.push(id);if(mode==="temp"){temporary.set(id,p);tempFiles.set(id,file);}
    else{state.photos.push(p);if(!await persistFile(id,file))lost=true;}
  }
  if(mode==="temp"&&batch.length){openViewer(batch,batch[0],true);return;}
  save();navigate(rootView);toast("已添加 "+batch.length+" 张"+(skipped?"，已跳过 "+skipped+" 张":"")+(lost?"；原图仅在本次会话可用":""));
}
function openViewer(ids,id,isTemp){
  sequence=ids.slice();current=sequence.indexOf(id);if(current<0)return;
  focusBefore=document.activeElement;tempView=isTemp;$("#viewer").hidden=false;$("#shell").inert=true;
  $("#film").innerHTML=sequence.map((key,i)=>{const p=byId(key),url=source(p);return '<button data-index="'+i+'" aria-label="'+esc(p.name)+'">'+(url?'<img src="'+esc(url)+'" loading="lazy" draggable="false" alt="">':icon("library"))+'</button>';}).join("");
  showCurrent();$("#stage").focus();
}
function updateViewerHeader(){const p=byId(sequence[current]);if(!p)return;$("#v-name").textContent=p.name;$("#v-meta").textContent=(current+1)+" / "+sequence.length+"　·　"+(dimensions(p)||ext(p));
  const fav=$("#v-fav");fav.classList.toggle("saved",p.favorite);fav.setAttribute("aria-pressed",!!p.favorite);fav.innerHTML=icon("heart")+(p.favorite?"已收藏":"收藏");fav.disabled=!!p.trashed;}
function showCurrent(){
  if(current<0)return;const p=byId(sequence[current]);if(!p)return;updateViewerHeader();zoom=1;panX=panY=0;const url=source(p);
  const img=$("#full");img.onload=geometry;img.onerror=()=>{img.hidden=true;$("#missing").hidden=false;$("#missing").textContent="无法读取这张图片";};
  img.hidden=!url;$("#missing").hidden=!!url;$("#missing").textContent="原图暂不可用，可在图库的图片菜单中重新定位。";if(url)img.src=url;else img.removeAttribute("src");img.alt=p.name;geometry();
  $('[data-act="prev"]').disabled=current===0;$('[data-act="next"]').disabled=current===sequence.length-1;
  $("#film").querySelector(".current")?.classList.remove("current");const thumb=$("#film").children[current];thumb.classList.add("current");thumb.scrollIntoView({block:"nearest",inline:"nearest"});
  if(!tempView){state.lastImage=p.id;save();}
}
function closeViewer(){
  $("#viewer").hidden=true;$("#shell").inert=false;$("#full").removeAttribute("src");$("#film").replaceChildren();
  current=-1;sequence=[];tempView=false;state.lastImage=null;
  for(const id of temporary.keys()){URL.revokeObjectURL(blobs.get(id));blobs.delete(id);}temporary.clear();tempFiles.clear();
  save();render();
  if(focusBefore?.isConnected)focusBefore.focus({preventScroll:true});else $("#gallery").focus({preventScroll:true});
}
function geometry(){
  if(current<0)return;const p=byId(sequence[current]),s=$("#stage"),img=$("#full");if(!p)return;
  const w=p.width||img.naturalWidth||1,h=p.height||img.naturalHeight||1;
  const scale=Math.min(s.clientWidth/w,s.clientHeight/h);const width=w*scale,height=h*scale;
  const maxX=Math.max(0,(width*zoom-s.clientWidth)/2),maxY=Math.max(0,(height*zoom-s.clientHeight)/2);
  panX=Math.min(maxX,Math.max(-maxX,panX));panY=Math.min(maxY,Math.max(-maxY,panY));
  img.style.width=width+"px";img.style.height=height+"px";img.style.left="50%";img.style.top="50%";
  img.style.transform="translate(-50%,-50%) translate("+panX+"px,"+panY+"px) scale("+zoom+")";
  s.classList.toggle("zoomed",zoom>1);$("#zoom").textContent=zoom===1?"适应窗口":Math.round(zoom*100)+"% · 适应窗口";
}
function step(delta){const next=current+delta;if(next>=0&&next<sequence.length){current=next;showCurrent();}}
$("#stage").addEventListener("wheel",e=>{e.preventDefault();const stage=e.currentTarget,r=stage.getBoundingClientRect(),old=zoom;zoom=Math.min(12,Math.max(1,zoom*(e.deltaY<0?1.18:1/1.18)));
  const x=e.clientX-r.left-r.width/2,y=e.clientY-r.top-r.height/2;panX=x-(x-panX)*zoom/old;panY=y-(y-panY)*zoom/old;geometry();},{passive:false});
$("#stage").addEventListener("pointerdown",e=>{if(zoom<=1||e.target.closest("button"))return;drag=[e.clientX-panX,e.clientY-panY];e.currentTarget.setPointerCapture(e.pointerId);e.currentTarget.classList.add("dragging");});
$("#stage").addEventListener("pointermove",e=>{if(drag){panX=e.clientX-drag[0];panY=e.clientY-drag[1];geometry();}});
["pointerup","pointercancel","lostpointercapture"].forEach(type=>$("#stage").addEventListener(type,()=>{drag=null;$("#stage").classList.remove("dragging");}));
$("#film").addEventListener("wheel",e=>{e.preventDefault();e.currentTarget.scrollLeft+=Math.abs(e.deltaX)>Math.abs(e.deltaY)?e.deltaX:e.deltaY;},{passive:false});
function actions(act,button,e){
  const id=button.closest("[data-id]")?.dataset.id,p=byId(id),ids=[...chosen];
  switch(act){
    case "nav":$("#shell").classList.toggle("nav-open");$("#scrim").hidden=!$("#shell").classList.contains("nav-open");break;
    case "trash-view":navigate(trash);break;case "settings":closeNav();settings();break;case "album-new":newAlbum();break;
    case "import-menu":menuUnder(button,[["选择图片…",()=>{relinkId=null;$("#pick-files").click();}],["选择目录…",()=>$("#pick-folder").click()],["临时打开图片…",()=>$("#pick-temp").click()]]);break;
    case "temp-open":$("#pick-temp").click();break;
    case "select":if(selecting)clearSelection();else{selecting=true;selectionUI();}break;
    case "large":case "compact":state.density=act;save();render();break;
    case "open":if(selecting||e.ctrlKey||e.metaKey||e.shiftKey)pick(id,e.shiftKey);else openViewer(visible.map(item=>item.id),id,false);break;
    case "favorite":favorite(p);break;case "pick":pick(id,e.shiftKey);break;case "photo-menu":{const r=button.getBoundingClientRect();pictureMenu(p,r.left,r.bottom,button);break;}
    case "all":visible.forEach(item=>chosen.add(item.id));selectionUI();break;case "cancel-select":clearSelection();break;
    case "group":groupsDialog(ids);break;case "move":moveDialog(ids);break;case "delete":trashDialog(ids);break;case "restore":restore(ids);break;
    case "dialog-close":$("#dialog").close();break;case "close-view":closeViewer();break;
    case "prev":step(-1);break;case "next":step(1);break;case "fit":zoom=1;panX=panY=0;geometry();break;
    case "viewer-fav":favorite(byId(sequence[current]));break;
  }
}
document.addEventListener("click",e=>{
  const b=e.target.closest("button");if(!b){if(!e.target.closest("#menu"))closeMenu();return;}
  if(b.dataset.command!==undefined){const action=menuActions[Number(b.dataset.command)];closeMenu();action?.();return;}
  closeMenu();if(b.id==="scrim"){closeNav();return;}if(b.dataset.page){navigate(b.dataset.page);return;}
  if(b.dataset.dest){$("#target").value=b.dataset.dest;return;}
  if(b.dataset.index!==undefined){current=Number(b.dataset.index);showCurrent();return;}
  actions(b.dataset.act,b,e);
});
$("#gallery").addEventListener("contextmenu",e=>{const card=e.target.closest(".card");if(!card)return;e.preventDefault();pictureMenu(byId(card.dataset.id),e.clientX,e.clientY,card.querySelector("button"));});
$("#search").addEventListener("input",e=>{query=e.target.value.trim();chosen.clear();render();$("#gallery").scrollTop=0;});
$("#gallery").addEventListener("scroll",()=>{clearTimeout(scrollTimer);scrollTimer=setTimeout(()=>{state.scroll[state.page]=$("#gallery").scrollTop;save();},140);});
$("#dialog").addEventListener("click",e=>{if(e.target===$("#dialog"))$("#dialog").close();});
for(const [selector,mode] of [["#pick-files","add"],["#pick-folder","add"],["#pick-temp","temp"]]){
  $(selector).addEventListener("change",async e=>{const input=e.target;try{await receive(input.files,mode);}catch(error){toast("无法读取所选图片："+error.message);}finally{input.value="";}});
}
window.addEventListener("resize",geometry);
document.addEventListener("keydown",e=>{
  if($("#dialog").open)return;
  if(!$("#menu").hidden){
    if(e.key==="Escape"){e.preventDefault();closeMenu(true);}
    if(["ArrowDown","ArrowUp"].includes(e.key)){e.preventDefault();const buttons=[...$("#menu").children],i=buttons.indexOf(document.activeElement);buttons[(i+(e.key==="ArrowDown"?1:-1)+buttons.length)%buttons.length].focus();}return;}
  if(current!==-1){if(e.key==="Escape"){e.preventDefault();closeViewer();}else if(e.key==="ArrowLeft"){e.preventDefault();step(-1);}else if(e.key==="ArrowRight"){e.preventDefault();step(1);}return;}
  if(e.target.tagName==="INPUT")return;
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==="a"){e.preventDefault();selecting=true;visible.forEach(p=>chosen.add(p.id));selectionUI();}
  if(e.key==="Escape"){clearSelection();closeNav();}
});
window.addEventListener("pagehide",()=>{state.scroll[state.page]=$("#gallery").scrollTop;save();});
(async()=>{await restoreBlobs();render();$("#gallery").scrollTop=state.scroll[state.page]||0;if(state.lastImage&&visible.some(p=>p.id===state.lastImage))openViewer(visible.map(p=>p.id),state.lastImage,false);})();
