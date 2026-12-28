// The profile is independent of the sensor stream. Only Apply can change saved values.
const tuning=(()=>{
 const fields=window.tuningFields;
 const devices={gpu:'Видеокарта',cpu:'Процессор (CPU)',ram:'Оперативная память (ОЗУ)'};
 const defaults=Object.fromEntries(fields.map(f=>[f.id,f.initial]));
 const isProfile=p=>p&&Object.keys(p).length===fields.length&&fields.every(f=>{
  const n=p[f.id];
  return Number.isInteger(n)&&n>=f.min&&n<=f.max&&(n-f.min)%f.step===0;
 });
 let stored=window.tuningValues;
 if(demo)try{stored=JSON.parse(localStorage.getItem('pulse.tuning'))}catch{}
 let applied=isProfile(stored)?{...stored}:{...defaults};
 let draft={...applied},pending=null;
 const state=$('profileState'),apply=$('applyTuning'),reset=$('resetTuning');
 const scale=f=>f.unit==='В'?1000:1;
 const display=(f,n)=>fmt(n/scale(f),f.unit==='В'?3:0)+' '+f.unit;
 const position=(f,n)=>100*(n-f.min)/(f.max-f.min)+'%';
 function slider(f){
  const symbol={'%':'fan','В':'bolt','°C':'temp','МГц':'wave'}[f.unit];
  const factor=scale(f);
  return `<div class="tuneField">
   <div class="row"><label for="${f.id}">${icon(symbol)}${esc(f.label)}</label>
   <output for="${f.id}" id="${f.id}Value"></output></div>
   <div class="tuneTrack"><input type="range" id="${f.id}" min="${f.min/factor}" max="${f.max/factor}" step="${f.step/factor}">
   <span class="savedTick" hidden></span></div>
   <div class="scale row"><span>${display(f,f.min)}</span><span id="${f.id}Reading"></span><span>${display(f,f.max)}</span></div>
  </div>`;
 }
 function loadChart(k){
  return `<div class="tuneGraph"><div class="row"><span>${icon('chart')}Нагрузка ${short[k]}</span><b id="${k}TrendValue">—</b></div>
    <svg id="${k}Trend" viewBox="0 0 300 60" preserveAspectRatio="none" aria-hidden="true"></svg>
    <div class="scale row"><span>1 мин</span><span>Сейчас</span></div></div>`;
 }
 $('tuningCards').innerHTML=Object.entries(devices).map(([k,name])=>
  `<article id="tune-${k}" aria-labelledby="tune-${k}-name" class="tuneCard" style="--color:var(--${k})">
   <div class="tuneDevice"><h2 id="tune-${k}-name">${icon(k)}${name}</h2>
   <div class="model" id="${k}TuningModel"></div>
   <div class="tuneTemp" title="По данным датчиков">${icon('temp')}<b id="${k}TuningTemp">—</b></div>
   <img alt="" src="${art[k]}"></div>
   ${fields.filter(f=>f.group===k).map(slider).join('')}
   ${k==='gpu'?'':loadChart(k)}
  </article>`).join('');

 function paint(f){
  const el=$(f.id),n=draft[f.id],value=display(f,n);
  el.value=n/scale(f);
  el.setAttribute('aria-valuetext',value);
  el.parentElement.style.setProperty('--level',position(f,n));
  $(f.id+'Value').textContent=value;
  const tick=el.nextElementSibling;
  tick.hidden=n===applied[f.id];
  tick.style.left=position(f,applied[f.id]);
  tick.title='В профиле — '+display(f,applied[f.id]);
  el.closest('.tuneField').classList.toggle('edited',!tick.hidden);
 }
 function statusLine(text,kind){
  state.textContent=text;
  state.dataset.kind=kind;
  const feedback=$('profileFeedback');
  feedback.textContent=kind==='normal'?'Локальный профиль Pulse':text;
  feedback.dataset.kind=kind;
 }
 function changed(){
  const dirty=fields.some(f=>draft[f.id]!==applied[f.id]);
  statusLine(dirty?'Есть изменения':'Профиль Pulse',dirty?'dirty':'normal');
 }
 function refresh(){
  for(const f of fields)paint(f);
  changed();
 }
 for(const f of fields){
  const el=$(f.id);
  el.oninput=()=>{
   draft[f.id]=Math.round(el.valueAsNumber*scale(f));
   paint(f);
   changed();
  };
 }
 function lock(busy){
  for(const f of fields)$(f.id).disabled=busy;
  reset.disabled=apply.disabled=busy;
  apply.setAttribute('aria-busy',String(busy));
 }
 function finish(success,temporary=false){
  if(!pending)return;
  if(success){
   applied=pending;
   refresh();
   if(page==='tuning')updateReadings();
   statusLine(temporary?'Применено до закрытия страницы':'Профиль сохранён','saved');
  }else statusLine('Не удалось сохранить профиль','error');
  pending=null;
  lock(false);
 }
 apply.onclick=()=>{
  if(pending||!isProfile(draft))return;
  pending={...draft};
  lock(true);
  statusLine('Сохранение…','normal');
  const json=JSON.stringify(pending);
  if(host){
   try{send('tuning:'+json)}catch{finish(false)}
  }else if(demo){
   try{localStorage.setItem('pulse.tuning',json);finish(true)}catch{finish(true,true)}
  }else finish(false);
 };
 reset.onclick=()=>{
  if(pending)return;
  draft={...defaults};
  refresh();
  if(state.dataset.kind==='dirty')statusLine('Сброшено. Нажмите «Применить»','dirty');
  else statusLine('Значения по умолчанию','normal');
 };
 refresh();

 function trend(k){
  const end=points.at(-1)?.t??0,start=end-60000;
  let d='',area='',first,last,y;
  const close=()=>{if(first!=null)area+='L'+last+' 60H'+first+'Z';first=null};
  for(let i=0;i<points.length;i++){
   const p=points[i];
   if(p.t<start)continue;
   const n=p[k+'Load'];
   if(p.gap||!valid(n))close();
   if(!valid(n))continue;
   last=+((p.t-start)/200).toFixed(1);
   y=+(57-pct(n)*.54).toFixed(1);
   const part=(first==null?'M':'L')+last+' '+y;
   d+=part;area+=part;
   first??=last;
  }
  close();
  $(k+'TrendValue').textContent=val(data[k+'Load'],'%');
  $(k+'Trend').innerHTML=`<defs><linearGradient id="${k}Fill" x1="0" x2="0" y1="0" y2="1">
   <stop stop-color="currentColor" stop-opacity=".25"/><stop offset="1" stop-color="currentColor" stop-opacity=".01"/></linearGradient></defs>
   <path d="M0 10H300M0 30H300M0 50H300" stroke="var(--grid)" stroke-dasharray="3 4"/>
   ${d?`<path d="${area}" fill="url(#${k}Fill)"/><path d="${d}" stroke="currentColor" stroke-width="2" fill="none" stroke-linejoin="round"/>
   <circle cx="${last}" cy="${y}" r="3" fill="currentColor"/>`:''}`;
 }
 function updateReadings(){
  for(const k of Object.keys(devices)){
   const model=$(k+'TuningModel');
   model.textContent=model.title=data[k+'Name']||'Нет данных об устройстве';
   $(k+'TuningTemp').textContent=val(temp(data[k+'Temp']),'°'+unit);
   if(k!=='gpu')trend(k);
  }
  // Keep the units exact. An RPM sensor cannot be compared to a fan percentage.
  const read=(group,kind,...names)=>(data.rows||[]).find(r=>r.group===group&&r.kind===kind&&
   (group!=='gpu'||r.device===data.gpuName)&&names.includes(r.name)&&valid(r.value))?.value;
  const actual={
   gpuCore:data.gpuClock, gpuTempLimit:data.gpuTemp, cpuCore:data.cpuClock,
   gpuFan:read('gpu','Control','GPU Fan','GPU Fan #1'), gpuMemory:read('gpu','Clock','GPU Memory','GPU Memory Clock'),
   gpuVoltage:read('gpu','Voltage','GPU Core','GPU Voltage'),
   cpuFan:read('board','Control','CPU Fan','CPU FAN','CPU_FAN'),
   cpuVoltage:read('cpu','Voltage','CPU Core','Core (SVI2 TFN)')??read('board','Voltage','CPU VCore','Vcore'),
   ramClock:read('ram','Clock','Memory Clock','DRAM Clock'),ramVoltage:read('board','Voltage','DRAM Voltage','VDIMM'),
   ramFan:read('board','Control','DIMM Fan','DRAM Fan','RAM Fan')
  };
  for(const f of fields){
   const el=$(f.id+'Reading'),n=actual[f.id];
   const reading=val(n,f.unit,f.unit==='В'?3:0);
   const atLimit=f.id==='gpuTempLimit'&&valid(n)&&n>=applied[f.id];
   el.classList.toggle('limitReached',atLimit);
   el.textContent=valid(n)?(paused?'Пауза ':atLimit?'⚠ ':'Сейчас ')+reading:'';
   el.title=valid(n)?(atLimit?'Достигнут лимит профиля. ':'')+'По датчику — '+reading+'. В профиле — '+display(f,applied[f.id]):'';
  }
 }
 return {finish,updateReadings};
})();
