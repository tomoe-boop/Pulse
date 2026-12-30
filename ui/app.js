'use strict';
const $=id=>document.getElementById(id), all=s=>[...document.querySelectorAll(s)];
const icons={
 stress:'M2 12h4l3-9 5 18 3-9h5',stop:'<rect x="5" y="5" width="14" height="14" rx="2" fill="currentColor"/>',
 gauge:'M3 19a10 10 0 1 1 18 0H3Zm9-5 5-6M6 13H5m7-7v1m6 6h1',
 info:'<circle cx="12" cy="12" r="9"/><path d="M12 11v5m0-9v.4"/>',
 fan:'<circle cx="12" cy="12" r="2"/><path d="M10 11C3 9 10 1 14 3c3 2-1 4-1 7m0 4c7 2 0 10-4 7-3-2 2-4 2-7m3-3c3-7 10 1 7 4-2 3-4-2-7-2m-4 0c-2 7-10 0-7-4 2-3 4 2 7 2"/>',
 broom:'M14 10 21 3m-9 5 4 4-2 2-4-4zM10 10c-1 3-4 4-8 4 2 5 7 8 13 7-1-2-2-4-1-7m-6 2 2 4',
 check:'m5 12 4 4L19 6',
 spin:'M21 12a9 9 0 1 1-9-9',
 trash:'M3 6h18M9 6V3h6v3m-10 0 1 14h12l1-14M10 10v6m4-6v6',
 external:'M14 4h6v6m0-6-9 9M9 5H5a1 1 0 0 0-1 1v13a1 1 0 0 0 1 1h13a1 1 0 0 0 1-1v-4',
 grid:'<rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/>',
 wave:'M2 12h5l3-9 4 18 3-9h5',pc:'<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8m-4-4v4"/>',
 pause:'M8 5v14m8-14v14',play:'M6 4l13 8-13 8Z',
 gear:'<circle cx="12" cy="12" r="3.3"/><path d="M10 2h4l.8 2.8 2 .9 2.6-1.1 2 3.5-2 2.2v3.4l2 2.2-2 3.5-2.6-1.1-2 .9L14 22h-4l-.8-2.8-2-.9-2.6 1.1-2-3.5 2-2.2v-3.4l-2-2.2 2-3.5 2.6 1.1 2-.9Z"/>',
 clock:'<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',save:'M12 3v12m-5-5 5 5 5-5M4 15v4a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-4',
 cpu:'<rect x="5" y="5" width="14" height="14" rx="2"/><rect x="9" y="9" width="6" height="6" rx=".5"/><path d="M9 2v3m6-3v3M9 19v3m6-3v3M2 9h3m-3 6h3m14-6h3m-3 6h3"/>',
 gpu:'<rect x="3" y="5" width="19" height="13" rx="2"/><circle cx="8.5" cy="11.5" r="3"/><circle cx="16.5" cy="11.5" r="3"/><path d="M3 3v17m5-2v2h9v-2"/>',
 ram:'<rect x="2" y="5" width="20" height="13" rx="2"/><path d="M6 9v4m4-4v4m4-4v4m4-4v4M5 18v2m4-2v2m6-2v2m4-2v2"/>',
 temp:'M9 14V5a3 3 0 0 1 6 0v9a5 5 0 1 1-6 0Zm3-5v8', bolt:'M13.5 2 4 14h7l-.5 8L20 10h-7Z',
 chart:'M3 3v16a2 2 0 0 0 2 2h16M6 15l5-6 4 3 6-7',
 right:'m9 6 6 6-6 6',chevron:'m6 9 6 6 6-6',x:'M6 6l12 12M6 18 18 6',
 drive:'M2 14l3-9a2 2 0 0 1 2-1h10a2 2 0 0 1 2 1l3 9M4 12h16a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2Zm2 4h.1m3.9 0h.1',
 wifi:'M2 8a15 15 0 0 1 20 0M5 12a11 11 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 20h.01',
 down:'M12 3v17m-6-6 6 6 6-6',up:'M12 21V4m-6 6 6-6 6 6',
 reset:'M3 11a9 9 0 1 1 2 7M3 4v7h7',search:'<circle cx="10" cy="10" r="7"/><path d="m15 15 6 6"/>',
 pie:'M10 3a9 9 0 1 0 11 11H10ZM14 2v8h8a9 9 0 0 0-8-8Z'
};
function icon(k){
 let s=icons[k];
 return '<i><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="'+(k==='pause'?3:1.75)+'" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">'+(s.startsWith('<')?s:'<path d="'+s+'"/>')+'</svg></i>';
}
all('[data-i]').forEach(i=>i.outerHTML=icon(i.dataset.i));
const demo=typeof window.sample==='function',host=demo?null:window.chrome?.webview;
const send=s=>host?.postMessage(s);
const groups={all:'Все датчики',cpu:'Процессор',gpu:'Видеокарта',ram:'Оперативная память',disk:'Накопители',board:'Материнская плата',net:'Сеть'};
const art={cpu:'@@cpu.webp@@',gpu:'@@gpu.webp@@',ram:'@@ram.webp@@'};const keys=['cpu','gpu','ram'],short={cpu:'ЦП',gpu:'ГП',ram:'ОЗУ'};
const hidden=new Set(),stats=new Map();
let data={},points=[],page='home',paused=false,metric='Load',unit='C',timer,hover=null,rate=1000;
const root=document.documentElement;
const themes={graphite:'Графит',light:'Светлая',ocean:'Океан',plum:'Слива',ice:'Иней',pine:'Хвоя',rose:'Сакура',amber:'Янтарь',sunset:'Закат',aurora:'Аврора',pixel:'8-бит'};
const reduced=matchMedia('(prefers-reduced-motion: reduce)');
let saved=window.pulseSettings;
if(demo){
 try{saved=JSON.parse(localStorage.getItem('pulse.prefs'))}catch{}
}
let language=saved?.language==='en'?'en':'ru';
$('language').value=language;
$('language').onchange=e=>{language=e.target.value;localize();savePrefs()};
let theme=Object.hasOwn(themes,saved?.theme)?saved.theme:'graphite';
let pixelFont=typeof saved?.pixelFont==='boolean'?saved.pixelFont:null;
$('pixelFont').onchange=e=>{pixelFont=e.target.checked;applyAppearance();savePrefs()};
const modelNames={gpu:'Дуэт',trio:'Трио',halo:'Ореол'};
let gpuModel=Object.hasOwn(modelNames,saved?.gpuModel)?saved.gpuModel:'gpu';
let oled=saved?.oled===true;
$('oled').onchange=e=>{oled=e.target.checked;applyAppearance();savePrefs()};
let snow=saved?.snow===true,background=false;
const sky=document.createElement('div');
sky.id='snowfall';
sky.setAttribute('aria-hidden','true');
document.body.append(sky);
function renderSnow(){
 const enabled=motion&&!reduced.matches;
 $('snow').disabled=!enabled;
 $('snow').checked=enabled&&snow;
 $('snow').parentElement.firstElementChild.textContent=enabled?'Падающие снежинки':'Снежинки · включите анимации';
 if(!snow||!enabled){sky.replaceChildren();return}
 sky.hidden=background||document.hidden;
 if(sky.hidden||sky.childElementCount)return;
 // Distribute the flakes across the viewport. Only transforms animate.
 for(let i=0;i<36;i++){
  const flake=document.createElement('span');
  const depth=Math.random();
  flake.style.left=(i+Math.random())*100/36+'%';
  flake.style.width=(5+depth*12)+'px';
  flake.style.opacity=.23+depth*.45;
  flake.style.animationDuration=(26-depth*15)+'s';
  flake.style.animationDelay=-Math.random()*26+'s';
  flake.style.setProperty('--drift',(Math.random()>.5?1:-1)*(16+Math.random()*42)+'px');
  if(depth>.25)flake.innerHTML='<svg viewBox="-12 -12 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round">'+
    [0,60,120,180,240,300].map(angle=>'<path transform="rotate('+angle+')" d="M0 0V-11M-3 -8L0 -5L3 -8"/>').join('')+'</svg>';
  sky.append(flake);
 }
}
document.addEventListener('visibilitychange',renderSnow);
$('snow').onchange=e=>{snow=e.target.checked;renderSnow();savePrefs()};
let motion=saved?.motion!==false;
rate=[1000,2000,5000].includes(saved?.rate)?saved.rate:1000;
unit=saved?.unit==='F'?'F':'C';
$('themes').innerHTML=Object.entries(themes).map(([k,name])=>
 '<button data-choice="'+k+'"><span class="preview" data-theme="'+k+'"><span></span>'+icon('check')+'</span>'+name+'</button>'
).join('');
function applyAppearance(){
 renderSnow();
 root.dataset.theme=theme;
 $('pixelFont').checked=pixelFont??(theme==='pixel');
 root.dataset.pixelFont=$('pixelFont').checked?'on':'off';
 root.dataset.oled=oled?'on':'off';
 $('oled').checked=oled;
 root.dataset.motion=motion&&!reduced.matches?'on':'off';
 $('motion').checked=motion&&!reduced.matches;
 $('motion').disabled=reduced.matches;
 $('motion').parentElement.firstElementChild.textContent=reduced.matches?'Анимации отключены в системе':'Анимации';
 all('[data-choice]').forEach(btn=>btn.setAttribute('aria-pressed',String(btn.dataset.choice===theme)));
}
$("updates").hidden=!host||demo;
$("checkUpdates").checked=saved?.checkUpdates===true;
$("checkUpdates").onchange=savePrefs;
$("checkNow").onclick=()=>send("check-update");
function savePrefs(){
 const json=JSON.stringify({theme,motion,rate,unit,snow,oled,pixelFont,gpuModel,language,checkUpdates:$("checkUpdates").checked});
 if(host)send('prefs:'+json);
 if(demo)try{localStorage.setItem('pulse.prefs',json)}catch{$('prefMessage').textContent='Настройки действуют до закрытия страницы.'}
}
applyAppearance();
reduced.addEventListener('change',applyAppearance);
$('motion').onchange=e=>{motion=e.target.checked;applyAppearance();savePrefs()};
$('rate').value=String(rate);
all('[data-unit]').forEach(btn=>btn.classList.toggle('active',btn.dataset.unit===unit));
function revealChart(){
 if(root.dataset.motion==='on')$('chart').animate([{opacity:.25,transform:'translateY(4px)'},{opacity:1,transform:'none'}],{duration:280,easing:'ease-out'});
}
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
const valid=Number.isFinite,fmt=(n,d=0)=>valid(n)?n.toFixed(d).replace('.',','):'—';
const val=(n,s,d=0)=>valid(n)?fmt(n,d)+' '+s:'—';
const temp=n=>!valid(n)?null:unit==='C'?n:n*1.8+32;
const time=n=>[Math.floor(n/3600),Math.floor(n/60)%60,n%60].map(i=>String(i).padStart(2,'0')).join(':');
const pct=n=>Math.min(100,Math.max(0,n||0));
function status(text,color){$('status').textContent=text;$('status').style.setProperty('--lamp',color)}
Object.entries(groups).forEach(([k,label])=>$('group').add(new Option(label,k)));
// Use a single 660x480 coordinate system for the source images and motion layers.
const models={gpu:art.gpu,trio:'@@trio.webp@@',halo:'@@halo.webp@@'};
const sheets={gpu:'@@rotors.webp@@',trio:'@@trioFans.webp@@',halo:'@@haloFans.webp@@'};
// Projected positions on the dual-fan Blender shroud, in the same 660x480
// coordinates as the still and each animation frame. Keep the lights stationary.
const duoLights=`<g class="duoLights" fill="none" stroke="currentColor" stroke-linecap="round">
 <path stroke-width="7" d="M108 233L431 347"/>
 <path stroke-width="9" d="M283 266L292 233 M352 163L393 141"/>
 <g transform="matrix(.938 .332 .521 -.597 330 203)" stroke-width="5">
  <path d="M-125 -103 A103 103 0 0 0 -214 51 M125 103 A103 103 0 0 0 214 -51"/>
  <path d="M-206 63L-201 69 M206 -63L201 -69"/>
 </g>
 <g transform="matrix(.938 .332 .521 -.597 330 187)" stroke-width="4">
  <circle cx="-125" r="23"/><circle cx="125" r="23"/>
 </g>
</g>`;
// Same camera as Duo. The rings sit on the shroud, just above the blades.
const haloLights=`<g class="haloLights" fill="none" stroke="currentColor">
 <path stroke-width="7" stroke-linecap="round" d="M108 233L431 347"/>
 <g transform="matrix(.938 .332 .521 -.597 330 202.4)" stroke-width="8">
  <circle cx="-125" r="99.1"/><circle cx="125" r="99.1"/>
 </g>
</g>`;
const trioLights=`<g class="trioLights" fill="none" stroke="currentColor" stroke-linecap="round">
 <path stroke-width="6" d="M240.5 272L420 326 M199 239L227 219 M268 156L272 129 M376 292L404 272 M445 210L449 182"/>
</g>`;
const lighting={gpu:duoLights,trio:trioLights,halo:haloLights};
$('gpuModels').innerHTML=Object.entries(modelNames).map(([id,name])=>
 `<button data-model="${id}" aria-pressed="${gpuModel===id}"><span class="gpuPreview"><img alt="" src="${models[id]}">${lighting[id]?`<svg aria-hidden="true" viewBox="0 0 660 480">${lighting[id]}</svg>`:''}</span>${name}</button>`
).join('');
function showModel(){
 root.dataset.gpuModel=gpuModel;
 art.gpu=models[gpuModel];
 for(const image of all('.gpuArt .still'))image.setAttribute('href',art.gpu);
 for(const image of all('.rotorSheet')){
  if(sheets[gpuModel])image.setAttribute('href',sheets[gpuModel]);
  else image.removeAttribute('href');
 }
 for(const button of all('#gpuModels button'))button.setAttribute('aria-pressed',String(button.dataset.model===gpuModel));
}
showModel();
function hardwareArt(k,cls){
 const rotors=sheets[gpuModel];
 const extra=k==='gpu'?`<svg width="660" height="480" overflow="hidden"><image class="rotorSheet" width="7920" height="480" ${rotors?'href="'+rotors+'"':''}/></svg>${duoLights}${trioLights}${haloLights}`:
 k==='ram'?[`M8 227L456 54`,`M135 295L583 121`].map((path,i)=>{
  const id='led-'+cls+i;
  return `<defs><linearGradient id="${id}" gradientUnits="userSpaceOnUse" x1="${i?135:8}" y1="0" x2="${i?583:456}" y2="0">
   <stop stop-color="#ff4c94"/><stop offset=".24" stop-color="#ad59ff"/><stop offset=".46" stop-color="#419dff"/>
   <stop offset=".66" stop-color="#34ffce"/><stop offset=".85" stop-color="#ffeb50"/><stop offset="1" stop-color="#ff5863"/>
  </linearGradient></defs><g class="ledStrip" stroke-linecap="round" stroke="url(#${id})" fill="none">
   <path d="${path}" stroke-width="40" opacity=".8" style="filter:blur(16px)"/>
   <path d="${path}" stroke-width="18"/><path d="${path}" stroke="white" opacity=".54" stroke-width="5"/>
  </g>`
 }).join(''):'';
 return `<svg viewBox="0 0 660 480" aria-hidden="true" class="${cls} hardware ${k}Art">
  <image class="still" width="660" height="480" href="${art[k]}"/>${extra}</svg>`;
}
$('cards').innerHTML=keys.map(k=>`<article id="${k}" class="component" style="--color:var(--${k})">
<div class="row device"><div class="badge">${icon(k)}</div><div class="identity"><h2>${groups[k]}</h2><div class="model">Определяем устройство…</div></div><button class="mini" data-detail="${k}" aria-label="Датчики · ${groups[k]}" title="Открыть датчики">${icon('right')}</button></div>
<div class="visual">${hardwareArt(k,'art')}
<div class="temp">—</div></div><div class="row load"><span>Нагрузка</span><b>—</b></div>
<div class="meter"><span></span></div><div class="stats"></div></article>`).join('');
$('legend').innerHTML=keys.map(k=>`<button data-line="${k}" style="--color:var(--${k})" aria-pressed="true"><span class="dot"></span>${short[k]}<b></b></button>`).join('');
function stat(i,label,value){return `<div><label>${icon(i)}${label}</label><b>${value}</b></div>`}
function cards(){
 for(let k of keys){
  const child=sel=>$(k).querySelector(sel), t=temp(data[k+'Temp']), load=data[k+'Load'];
  child('.model').textContent=child('.model').title=data[k+'Name']||'Определяем устройство…';
  const source=k==='cpu'?'Датчик ЦП':k==='ram'?'Датчик ОЗУ':null;
  child('.temp').title=source?(data.info?.[source]||''):'';
  const display=valid(t)?fmt(t)+'<small>°'+unit+'</small>':data.rows?'<button class="absent" title="Почему нет показаний?" data-help><strong>—</strong>Нет данных ⓘ</button>':'—';
  const el=child('.temp');
  if(el.dataset.value!==display){
   el.innerHTML=display;el.dataset.value=display;
   if(valid(t)&&root.dataset.motion==='on')el.animate([{opacity:.78,transform:'translateY(2px)'},{opacity:1,transform:'none'}],{duration:240,easing:'ease-out'});
  }
  $('legend').querySelector('[data-line="'+k+'"] b').textContent=metric==='Load'?val(load,'%'):val(t,'°'+unit);
  child('.load b').textContent=val(load,'%');
  child('.meter span').style.width=pct(load)+'%';
  const clockLabel=k!=='cpu'?'Частота':data.estimatedClock?'Оценка ОС':'Средняя частота';
  const markup=k==='ram'?stat('pie','Занято',val(data.used,'ГБ',1))+stat('ram','Свободно',val(valid(data.total)?data.total-data.used:null,'ГБ',1)):
    stat('wave',clockLabel,val(valid(data[k+'Clock'])?data[k+'Clock']/1000:null,'ГГц',2))+stat('bolt','Мощность',val(data[k+'Power'],'Вт'));
  const box=child('.stats');
  if(box.dataset.markup!==markup){box.innerHTML=markup;box.dataset.markup=markup}
  if(k==='cpu'){
   child('.load').title=data.info?.['Нагрузка ЦП']||'';
   box.firstElementChild.title=[data.info?.['Частота ЦП'],valid(data.cpuPeak)?'Максимум среди ядер — '+val(data.cpuPeak,'МГц'):'',
    valid(data.cpuEffective)?'Средняя эффективная — '+val(data.cpuEffective,'МГц'):''].filter(Boolean).join('\n');
  }
 }
}
const volume=v=>`<div class="volume"><div class="row"><b>Диск ${esc(v.name)}</b><span>${fmt(v.used)} из ${fmt(v.total)} ГБ</span></div><div class="track"><div style="width:${pct(v.used/v.total*100)}%"></div></div></div>`;
function disks(){
 const list=(data.volumes||[]).map(volume),empty=data.rows?'<p>Локальные диски не найдены</p>':'<p>Идёт поиск дисков…</p>';
 const volumes=list.join('')||empty;
 if($('disks').dataset.markup!==volumes){
  $('volumes').innerHTML=list.slice(0,2).join('')||empty;
  $('disks').innerHTML=volumes;
  $('disks').dataset.markup=volumes;
 }
 $('allDisks').title=list.length>2?'Ещё дисков — '+(list.length-2):'Сведения о дисках';
}
function network(){
 const nic=$('networkAdapter');
 nic.textContent=nic.title=data.adapter||'';
 function speed(mbps){
  if(!valid(mbps))return '—';
  let [n,u]=mbps>=1000?[mbps/1000,'Гбит/с']:mbps>=1||!mbps?[mbps,'Мбит/с']:mbps>=.001?[mbps*1000,'Кбит/с']:[mbps*1e6,'бит/с'];
  return fmt(n,n>=100?0:n>=10?1:2)+' <small>'+u+'</small>';
 }
 $('network').innerHTML=['down','up'].map((k,i)=>{
  let recent=points.slice(-36),max=Math.max(.01,...recent.map(p=>p[k]||0)),d='';
  recent.forEach((p,j)=>{if(valid(p[k]))d+=((j&&!p.gap&&valid(recent[j-1][k]))?'L':'M')+(36-recent.length+j)*4+','+(30-p[k]*27/max).toFixed(2)});
  let color=i?'var(--gpu)':'var(--ram)';
  return `<div class="speed"><label>${icon(k)}${i?'Отправка':'Приём'}</label><b title="${valid(data[k])?val(data[k]/8,'МБ/с',3):'—'}">${speed(data[k])}</b><svg class="spark" viewBox="0 0 140 32" preserveAspectRatio="none"><path d="${d}" stroke="${color}" stroke-width="1.6" stroke-linejoin="round" fill="none"/></svg></div>`;
 }).join('');
}
function draw(){
 if(page!=='home')return;
 let w=$('plot').clientWidth,h=$('plot').clientHeight,l=39,r=w-6,top=14,b=h-27;
 let seconds=+$('range').value,end=points.at(-1)?.t||Date.now(),start=end-seconds*1000;
 const pts=points.filter(p=>p.t>=start),value=(p,k)=>metric==='Temp'?temp(p[k+'Temp']):p[k+'Load'];
 let ymax=metric==='Load'?100:unit==='C'?100:225;
 if(metric==='Temp') for(let p of pts) for(let k of keys) ymax=Math.max(ymax,Math.ceil(value(p,k)/20)*20);
 const x=t=>l+(r-l)*(t-start)/(end-start),y=n=>b-(b-top)*Math.min(1,Math.max(0,n/ymax));
 const yunit=metric==='Load'?'%':'°';
 let s='',has=false;
 function label(a,z,str,anchor){return `<text x="${a}" y="${z}" fill="var(--muted)" font-size="11.5" text-anchor="${anchor}">${str}</text>`}
 for(let i=0;i<5;i++){
  const n=ymax*i/4,j=y(n);
  s+=label(l-11,j+4,Math.round(n)+yunit,'end')+`<path d="M${l} ${j}H${r}" stroke="var(--grid)" stroke-dasharray="4 4"/>`;
 }
 const ticks=w<450?3:6;
 for(let i=0;i<=ticks;i++){
  let sec=seconds*i/ticks;
  s+=label(r-(r-l)*i/ticks,h-2,i?(sec>=60?fmt(sec/60,sec%60?1:0)+' мин':sec+' с'):'Сейчас',i===0?'end':i===ticks?'start':'middle');
 }
 for(const k of keys){
  if(hidden.has(k))continue;
  const color='var(--'+k+')';
  s+=`<defs><linearGradient id="grad${k}" x1="0" x2="0" y1="0" y2="1"><stop stop-color="${color}" stop-opacity=".16"/><stop offset="1" stop-color="${color}" stop-opacity="0"/></linearGradient></defs>`;
  let d='',a,z,v;
  function flush(){
   if(!d)return;
   s+=`<path d="${d}L${z} ${b}H${a}Z" fill="url(#grad${k})"/><path d="${d}" stroke="${color}" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" fill="none"/><circle cx="${z}" cy="${v}" r="4" fill="${color}" stroke="var(--card)" stroke-width="1.5"/>`;
   d='';
  }
  for(const p of pts){
   let n=value(p,k);
   if(!valid(n)||p.gap)flush();
   if(!valid(n))continue;
   has=true;
   const xx=+x(p.t).toFixed(1),yy=+y(n).toFixed(1);
   if(!d){a=xx;d='M'+a+' '+yy}
   else{const mid=(xx+z)/2;d+='C'+mid+' '+v+' '+mid+' '+yy+' '+xx+' '+yy}
   z=xx;v=yy;
  }
  flush();
 }
 if(!has)s+=label((l+r)/2,b/2+5,data.rows?'Нет показаний за этот период':'Ожидание показаний…','middle');
 const tip=$('tip');tip.hidden=true;
 if(hover!=null&&pts.length&&hover>=x(pts[0].t)-6&&hover<=r+5){
  const p=pts.reduce((a,p)=>Math.abs(x(p.t)-hover)<Math.abs(x(a.t)-hover)?p:a);
  let u=x(p.t);
  s+=`<path d="M${u} ${top}V${b}" stroke="var(--text)" stroke-opacity=".5" stroke-dasharray="3 4"/>`;
  tip.innerHTML=new Date(p.t).toLocaleTimeString('ru-RU')+keys.filter(k=>!hidden.has(k)).map(k=>`<span style="color:var(--${k})">${short[k]}　${val(value(p,k),metric==='Temp'?'°'+unit:'%')}</span>`).join('');
  tip.hidden=false;tip.style.left=(u>w-125?u-tip.offsetWidth-12:u+12)+'px';
 }
 $('chart').innerHTML=s;
}
const units={Temperature:'°C',Load:'%',Clock:'МГц',Power:'Вт',Voltage:'В',Current:'А',Fan:'об/мин',Flow:'л/ч',Control:'%',Level:'%',Data:'ГБ',SmallData:'МБ',Throughput:'Б/с',Energy:'мВт·ч',Mbps:'Мбит/с',Frequency:'Гц',Conductivity:'мкСм/см',Humidity:'%',TimeSpan:'с',Timing:'нс',Noise:'дБА'};
function formatted(row,n){
 return row.kind==='Temperature'?val(temp(n),'°'+unit,1):val(n,units[row.kind]||'',row.kind==='Fan'?0:row.kind==='Voltage'?3:1);
}
const types={Temperature:'Температура',Load:'Нагрузка',Power:'Мощность',Voltage:'Напряжение',Current:'Ток',Clock:'Частота',Frequency:'Частота',Fan:'Вентилятор',Control:'Регулировка',Throughput:'Скорость',Data:'Объём',SmallData:'Объём',Energy:'Энергия'};
function sensorLabel(r){
 return types[r.kind]&&!/[А-Яа-я]/.test(r.name)?types[r.kind]+' · '+r.name:r.name;
}
function getRows(){
 return (data.rows||[]).map(r=>{let s=stats.get(r.id);return {...r,values:[r.value,s?.min,s?.max].map(n=>formatted(r,n))}});
}
function table(){
 let f=$('group').value,q=$('query').value.toLowerCase().trim();
 $('readings').innerHTML=getRows().filter(r=>(f==='all'||r.group===f)&&translated([r.name,r.device,groups[r.group],r.kind,types[r.kind]].join(' ')).toLowerCase().includes(q))
 .map(r=>`<tr><td>${esc(sensorLabel(r))}<small>${esc(r.device)}</small></td>${r.values.map(v=>'<td>'+esc(v)+'</td>').join('')}</tr>`).join('')||'<tr><td colspan="4">Нет доступных показаний</td></tr>';
}
/*TUNING_SCRIPT*/
/*GPU_ENGINE*/
/*STRESS_SCRIPT*/
/*NATIVE_STRESS*/
function sensorAccess(){
 const {help,driver}=data;
 const missing=!valid(data.cpuTemp)||!valid(data.ramTemp);
 $('access').hidden=demo||!host||!help||!driver||page==='sensors'||page==='tuning'||page==='stress'||(!missing&&page!=='system');
 if($('access').hidden)return;
 $('accessTitle').textContent=help.title+' · PawnIO — '+driver.description;
 $('accessHint').textContent=help.hint;
 $('getDriver').hidden=!missing||!help.download;
 $('restart').textContent=help.elevate?'Перезапустить от администратора':'Перезапустить Pulse';
 $('restart').title='При перезапуске история текущего сеанса будет сброшена';
 $('restart').hidden=!missing;
}
$('getDriver').onclick=()=>send('pawnio');
$('restart').onclick=()=>send(data.help?.elevate?'elevate':'restart');
function update(){
 sensorAccess();
 if(page==='stress')nativeStress.active()?nativeStress.refresh():stress.refresh();
 if(page==='home'){cards();disks();network();draw()}
 if($('memory').open)memoryUsage();
 if(page==='sensors')table();
 if(page==='tuning')tuning.updateReadings();
 if(page==='system'){
  let info={...data.info,'Процессор':data.cpuName,'Основной ГП':data.gpuName,'Память':data.ramName};
  $('info').innerHTML=Object.entries(info).map(([k,v])=>'<div><span>'+esc(k)+'</span><b>'+esc(v||'—')+'</b></div>').join('');
  disks();
 }
}
function collect(){
 for(let r of data.rows||[]){
  if(!valid(r.value))continue;
  const old=stats.get(r.id);
  stats.set(r.id,{min:Math.min(r.value,old?.min??Infinity),max:Math.max(r.value,old?.max??-Infinity)});
 }
}
let gap=false;
function accept(d,t=Date.now(),paint=true){
 if(paused)return;
 $('notice').hidden=!d.error&&!d.failures?.length;
 $('notice').textContent=d.error||(d.failures?.length?'Недоступные устройства — '+d.failures.join(', '):'');
 if(d.error){
  status('Ошибка','var(--danger)');gap=true;
  data={cpuName:data.cpuName,gpuName:data.gpuName,ramName:data.ramName,rows:[]};
  $('export').disabled=true;update();return;
 }
 data=d;
 if(page==='stress')stress.sample();
 let p={t,down:d.down,up:d.up,gap:gap||t-points.at(-1)?.t>rate*2+1500};
 gap=false;
 keys.forEach(k=>{p[k+'Temp']=d[k+'Temp'];p[k+'Load']=d[k+'Load']});
 points.push(p);while(points[0]?.t<t-900000||points.length>950)points.shift();
 collect();
 if(paint){
  $('pause').disabled=$('export').disabled=false;
  status(demo?'Деморежим':'Мониторинг',demo?'var(--demo)':'var(--ok)');
  $('up').textContent=time(d.uptime);update();
 }
}
function navigate(id,group='all'){
 if(page==='stress'&&id!=='stress'){nativeStress.stop();stress.stop('Вы вышли из теста');send('stress-close')}
 if(page!=='stress'&&id==='stress')send('stress-open');
 page=id;hover=null;$('title').textContent={home:'Обзор системы',sensors:'Датчики',tuning:'Разгон',stress:'Стресс-тест',system:'Система'}[id];
 $('monitorActions').hidden=$('uptime').hidden=id==='tuning'||id==='stress';
 $('profileState').hidden=id!=='tuning';
 all('[data-page]').forEach(btn=>{const on=btn.dataset.page===id;btn.classList.toggle('active',on);btn.setAttribute('aria-current',on?'page':'false');$(btn.dataset.page).hidden=!on});
 if(id==='sensors'){$('group').value=group;$('query').value=''}
 update();window.scrollTo(0,0);
}
function save(){
 const csv=[['Pulse '+(demo?'(демо) ':'')+new Date(points.at(-1).t).toLocaleString(language==='en'?'en-US':'ru-RU')],['Раздел','Устройство','Датчик','Сейчас','Минимум','Максимум'],...getRows().map(r=>[groups[r.group],r.device,sensorLabel(r),...r.values])].map(a=>a.map(v=>'"'+translated(String(v??'')).replace(/^[\s]*[=+@-]/,m=>"'"+m).replaceAll('"','""')+'"').join(';')).join('\r\n');
 if(!demo)return send('csv:'+csv);
 const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['\ufeff'+csv],{type:'text/csv;charset=utf-8'}));a.download='Pulse-demo.csv';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),3000);
}
function schedule(){clearInterval(timer);if(demo&&!paused)timer=setInterval(()=>accept(window.sample()),rate)}
$('pause').title='Приостановить';
$('pause').onclick=()=>{
 paused=!paused;gap=true;
 if(page==='stress'){nativeStress.stop();stress.stop('Мониторинг приостановлен');nativeStress.active()?nativeStress.refresh():stress.refresh()}
 $('pause').innerHTML=icon(paused?'play':'pause');
 $('pause').ariaLabel=$('pause').title=paused?'Продолжить':'Приостановить';
 status(paused?(demo?'Демо · пауза':'Пауза'):(demo?'Деморежим':'Мониторинг'),paused||demo?'var(--demo)':'var(--ok)');
 if(page==='tuning')tuning.updateReadings();
 send(paused?'pause':'resume');schedule();
};
$('rate').onchange=e=>{rate=+e.target.value;savePrefs();schedule()};

let cleaning=false,toastTimer;
function memoryUsage(){
 $('memoryCaption').textContent=paused?'Занято на паузе':'Занято памяти';
 $('memoryUsage').textContent=valid(data.used)&&valid(data.total)?fmt(data.used,1)+' из '+fmt(data.total,1)+' ГБ':'—';
 $('memoryMeter').style.width=pct(data.ramLoad)+'%';
}
function showResult(output,{success,message}){
 output.hidden=false;
 output.dataset.success=String(success);
 output.textContent=message;
 if(output===$('toast')){
  clearTimeout(toastTimer);
  toastTimer=setTimeout(()=>output.hidden=true,7500);
 }
}
function cleanResult(result){
 cleaning=false;
 $('clean').disabled=false;
 $('clean').removeAttribute('aria-busy');
 showResult($('memory').open?$('memoryResult'):$('toast'),result);
 if($('memory').open){
  $('memoryScope').hidden=$('memoryHint').hidden=true;
  $('confirmClean').hidden=true;
  $('cancelClean').textContent='Закрыть';
  $('cancelClean').focus();
 }
}
$('clean').onclick=()=>{
 if(cleaning)return;
 $('toast').hidden=true;
 $('memoryResult').hidden=!!host;
 $('memoryResult').removeAttribute('data-success');
 $('memoryResult').textContent=host?'':'Очистка доступна только в приложении Pulse для Windows.';
 $('memoryScope').hidden=!host;
 $('expandedClean').disabled=false;
 $('memoryHint').hidden=false;
 $('cancelClean').textContent=host?'Отмена':'Закрыть';
 $('confirmClean').hidden=!host;
 $('confirmClean').disabled=false;
 $('confirmClean').innerHTML=icon('broom')+'Очистить ОЗУ';
 memoryUsage();
 $('memory').showModal();
};
$('closeMemory').onclick=$('cancelClean').onclick=()=>$('memory').close();
$('confirmClean').onclick=()=>{
 if(!host||cleaning||!$('memory').open)return;
 cleaning=true;
 $('clean').disabled=$('confirmClean').disabled=true;
 $('clean').setAttribute('aria-busy','true');
 $('confirmClean').innerHTML=icon('spin')+'Очистка…';
 $('cancelClean').textContent='Скрыть';
 $('expandedClean').disabled=true;
 send($('expandedClean').checked?'clean-memory-expanded':'clean-memory');
};
if(host&&document.body.hasAttribute('data-installed')){
 $('removal').hidden=false;
 $('uninstall').onclick=()=>send('uninstall');
}
$('settings').onclick=()=>$('prefs').showModal();$('close').onclick=()=>$('prefs').close();
$('export').onclick=save;$('export').ariaLabel='Сохранить отчёт CSV';$('export').title='Сохранить показания всех датчиков в CSV';
$('query').oninput=$('group').onchange=table;
$('reset').onclick=()=>{stats.clear();collect();table()};
$('range').onchange=()=>{draw();revealChart()};
$('plot').onpointermove=e=>{hover=e.clientX-$('plot').getBoundingClientRect().left;draw()};
$('plot').onpointerleave=()=>{hover=null;draw()};
$('allDisks').onclick=()=>navigate('system');
document.addEventListener('click',e=>{
 const b=e.target.closest('button');if(!b)return;
 const d=b.dataset;
 if(d.model&&Object.hasOwn(models,d.model)){gpuModel=d.model;showModel();savePrefs()}
 if(d.choice){theme=d.choice;applyAppearance();savePrefs()}
 if(d.page)navigate(d.page);
 if(d.detail)navigate('sensors',d.detail);
 if('help' in d)navigate('system');
 if(d.line){
  if(hidden.has(d.line))hidden.delete(d.line);else if(hidden.size<2)hidden.add(d.line);
  b.classList.toggle('off',hidden.has(d.line));b.setAttribute('aria-pressed',String(!hidden.has(d.line)));draw();
 }
 if(d.metric||d.unit){
  if(d.metric){metric=d.metric;revealChart()}else{unit=d.unit;savePrefs()}
  [...b.parentNode.children].forEach(el=>el.classList.toggle('active',el===b));update();
 }
});
new ResizeObserver(draw).observe($('plot'));
update();
if(demo){
 $('about').textContent='Pulse 1.17.0 · Демонстрационные данные. Датчики вашего ПК не считываются.';
 const now=Date.now();
 for(let i=900;i>=0;i--)accept(window.sample(),now-i*1000,i===0);
 schedule();
}else if(host){
 host.addEventListener('message',({data:payload})=>{
  if(payload.type==="update-state"){$("checkNow").disabled=payload.busy;$("updateStatus").textContent=payload.text;return}
  if(payload.type==='load-state'||payload.type==='load-limits')nativeStress.receive(payload);
  else if(payload.type==='fans'){
   const model=payload.model??'gpu';
   if(model===gpuModel){sheets[model]=payload.rotors;showModel()}
  }
  else if(payload.type==='posters')stress.setPosters(payload);
  else if(payload.type==='background'){background=payload.hidden;renderSnow();root.classList.toggle('background',background);
   if(background){nativeStress.stop();stress.stop('Окно свёрнуто')}}
  else if(payload.type==='memory-clean')cleanResult(payload);
  else if(payload.type==='tuning-state'){
   tuning.receive(payload);
   if(!payload.success){nativeStress.stop();stress.stop('Проверьте настройки оборудования')}
   if(!payload.success&&payload.message&&page!=='tuning')showResult($('toast'),payload);
  }
  else if(payload.type==='preferences-error')$('prefMessage').textContent=payload.message;
  else accept(payload);
 });
 send('ready');
}else{status('Нет связи','#ff804c');$('notice').hidden=false;$('notice').textContent='Для чтения датчиков откройте Pulse.exe в Windows.'}

/*I18N*/
