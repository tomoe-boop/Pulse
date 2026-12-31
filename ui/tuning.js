// Only the HTML demo uses the example ranges. Real controls come from the polling thread.
const tuning=(()=>{
 const schema=window.tuningFields;
 const devices={gpu:'Видеокарта',cpu:'Процессор (CPU)',ram:'Оперативная память (ОЗУ)'};
 const defaults=Object.fromEntries(schema.map(f=>[f.id,f.initial]));
 let saved={},voltageTool='',reference=null;
 let fields=[],applied={},draft={},busy=false,active=false;
 const state=$('profileState'),apply=$('applyTuning'),reset=$('resetTuning');
 const scale=f=>f.unit==='мкВ'?1000000:f.unit==='В'?1000:1;
 const display=(f,n)=>f.fan&&n===f.min||!demo&&f.id==='cpuCore'&&n===0?'Авто':
   f.unit==='1/1024 V'?fmt(n*1000/1024,3)+' мВ':f.unit==='мкВ'?fmt(n/1000000,5)+' В':fmt(n/scale(f),f.unit==='В'?3:0)+' '+f.unit;
 const position=(f,n)=>100*(n-f.min)/(f.max-f.min)+'%';
 function slider(f){
  const symbol=f.id==='cpuVoltage'?'bolt':f.id==='cpuMax'?'cpu':{'Вт':'bolt','%':'fan','В':'bolt','°C':'temp','МГц':'wave'}[f.unit];
  if(f.disabled)return `<div class="tuneField unavailable">
    <div class="row"><label>${icon(symbol)}${esc(f.label)}</label><output id="${f.id}Value">—</output></div>
    <div class="why">${esc(f.reason)}</div><span class="observed" id="${f.id}Reading"></span>
    ${f.id==='cpuVoltage'&&voltageTool?`<button id="probeVoltage" class="outlined">Проверить управление</button>
      <div class="voltageActions"><button class="outlined" id="openVoltageTool">${esc(voltageTool)} ${icon('external')}</button>
      <button class="outlined" id="compareV" disabled>Сравнить</button></div><small id="voltageDelta"></small>`:''}</div>`;
  const factor=scale(f);
  return `<div class="tuneField">
   <div class="row"><label title="${esc(f.source)}" for="${f.id}">${icon(symbol)}${esc(f.label)}</label>
   <output for="${f.id}" id="${f.id}Value"></output></div>
   ${f.id==='cpuVoltage'&&!demo?`<small class="voltageSource">${esc(f.source)} · ${f.unit==='PSM'?'Шаги кривой':f.unit==='мкВ'?'Уставка P0':'Смещение'} · Исходное значение ${display(f,f.max)}</small>`:''}
   ${f.source==='NVIDIA NVML · Acoustic'?'<small class="voltageSource">Доступность записи проверяется при применении.</small>':''}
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
 function render(rows){
 $('tuningCards').innerHTML=Object.entries(devices).map(([k,name])=>
  `<article id="tune-${k}" aria-labelledby="tune-${k}-name" class="tuneCard" style="--color:var(--${k})">
   <div class="tuneDevice"><h2 id="tune-${k}-name">${icon(k)}${name}</h2>
   <div class="model" id="${k}TuningModel"></div>
   <div class="tuneTemp" title="По данным датчиков">${icon('temp')}<b id="${k}TuningTemp">—</b></div>
   ${hardwareArt(k,'tuneArt')}</div>
   ${rows.filter(f=>f.group===k).map(slider).join('')}
   ${k==='gpu'?'':loadChart(k)}
  </article>`).join('');

 if($('openVoltageTool')){
  $('probeVoltage').onclick=()=>submit('voltage-probe');
  $('openVoltageTool').onclick=()=>send('voltage-tool');
  $('compareV').onclick=()=>{
   reference=reference?null:vcore();
   updateReadings();
  };
 }
 for(const f of fields){
  const el=$(f.id);
  el.oninput=()=>{
   draft[f.id]=Math.round(el.valueAsNumber*scale(f));
   paint(f);
   status(dirty()?'Есть изменения':'Готово',dirty()?'dirty':'normal');
  };
  paint(f);
 }
 if(page==='tuning')updateReadings();
 }
 function paint(f){
  const el=$(f.id),n=draft[f.id],value=display(f,n);
  el.value=n/scale(f);
  el.setAttribute('aria-valuetext',value);
  el.parentElement.style.setProperty('--level',position(f,n));
  $(f.id+'Value').textContent=value;
  const tick=el.nextElementSibling;
  tick.hidden=n===applied[f.id];
  tick.style.left=position(f,applied[f.id]);
  tick.title='До изменения — '+display(f,applied[f.id]);
  el.closest('.tuneField').classList.toggle('edited',!tick.hidden);
 }
 const changes=()=>Object.fromEntries(fields.filter(f=>draft[f.id]!==applied[f.id]).map(f=>[f.id,draft[f.id]]));
 const dirty=()=>Object.keys(changes()).length>0;
 function status(text,kind,message=''){
  state.textContent=text;
  state.dataset.kind=kind;
  const feedback=$('profileFeedback');
  feedback.textContent=message||(demo?'Демонстрационный профиль':text);
  feedback.dataset.kind=kind;
  for(const f of fields)$(f.id).disabled=busy;
  if($('probeVoltage'))$('probeVoltage').disabled=active||busy||dirty()||paused;
  reset.disabled=busy||!(dirty()||active);
  apply.disabled=busy||!dirty();
  $('loadSaved').disabled=busy||dirty()||active||!Object.keys(saved).length;
  $('verifyProfile').disabled=busy||dirty()||!(active||Object.keys(saved).length);
  $('adminTuning').disabled=busy||dirty();
  apply.setAttribute('aria-busy',String(busy));
 }
 function receive(payload){
  const checking=busy&&$('probeVoltage')&&payload.controls.some(c=>c.id==='cpuVoltage');
  busy=false;
  voltageTool=payload.voltageTool||'';
  saved=payload.saved||{};
  $('hardwareProfile').hidden=false;
  $('machineName').textContent=payload.machine||'Текущий компьютер';
  const summary=payload.controls.filter(c=>c.id in saved).map(c=>c.label+' '+display(c,saved[c.id]));
  $('savedInfo').textContent=[payload.profile,...summary].filter(Boolean).join(' · ');
  active=payload.controls.some(c=>c.active);
  const rows=schema.map(f=>{
   const option=payload.controls.find(c=>c.id===f.id);
   if(option?.unknown)return {...f,disabled:true,reason:'Состояние неизвестно. Повторите сброс.'};
   return option?{...f,...option}:{...f,disabled:true,reason:payload.reasons[f.id]||'Не поддерживается'};
  });
  fields=rows.filter(f=>!f.disabled);
  applied=Object.fromEntries(fields.map(f=>[f.id,f.current]));
  draft={...applied};
  render(rows);
  if($('openVoltageTool'))$('openVoltageTool').hidden=payload.vendorInstalled===false;
  $('adminTuning').hidden=!payload.canElevate||active;
  const ready=fields.length?'Доступно '+fields.length+' из '+schema.length:'Нет доступных регуляторов';
  status(!payload.success?'Проверьте настройки':active?'Настройки активны':ready,
   !payload.success?'error':active?'saved':'normal',payload.message||ready);
  $('tuningHint').textContent=active?'Крестик свернёт Pulse в трей. Чтобы вернуть исходные настройки и выйти, откройте меню значка Pulse.':'Для ГП, напряжения ЦП и кулеров нужны свежие показания температуры. Пределы и сброс привязаны к началу сеанса. После проверки Pulse сохранит профиль.';
  if(checking&&$('cpuVoltage')&&page==='tuning')$('cpuVoltage').scrollIntoView({block:'center'});
  else if(payload.message&&page==='tuning')$('profileFeedback').scrollIntoView({block:'nearest'});
 }
 function submit(message){
  busy=true;
  status(message==='voltage-probe'?'Проверяем доступ к напряжению…':message==='tuning-verify'?'Сверяем настройки…':'Ждём подтверждения…','normal');
  try{send(message)}catch{busy=false;status('Ошибка связи','error')}
 }
 $('loadSaved').onclick=()=>{
  draft={...applied,...saved};
  for(const f of fields)paint(f);
  status(dirty()?'Профиль загружен':'Значения совпадают',dirty()?'dirty':'normal',
   dirty()?'Проверьте значения и нажмите «Применить».':'Сохранённые значения уже выбраны.');
 };
 $('verifyProfile').onclick=()=>submit('tuning-verify');
 $('adminTuning').onclick=()=>send('elevate');
 apply.onclick=()=>{
  if(busy||!dirty())return;
  if(!demo){submit('tuning:'+JSON.stringify(changes()));return}
  applied={...draft};active=true;
  render(fields);
  status('Демо · применено','saved');
 };
 reset.onclick=()=>{
  if(busy)return;
  if(!demo&&active){submit('tuning-reset');return}
  draft=demo?{...defaults}:{...applied};
  for(const f of fields)paint(f);
  status('Сброшено',dirty()?'dirty':'normal');
 };
 if(demo){
  fields=schema;applied={...defaults};draft={...defaults};
  render(schema);
  $('tuningHint').textContent='Деморежим. Настройки оборудования не меняются.';
  status('Деморежим','normal');
 }else{
  render(schema.map(f=>({...f,disabled:true,reason:'Проверяем поддержку…'})));
  status('Проверка…','normal');
 }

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
 function vcore(){
  for(const [group,names] of [['cpu',['Core (SVI2 TFN)','Core (SVI3 TFN)','CPU Core Voltage (SVI2 TFN)','CPU VDDCR_VDD Voltage (SVI3 TFN)','Vcore','CPU Core','CPU VCore']],['board',['CPU VR VOUT','CPU VCore','Vcore']]]){
   for(const name of names){
    const row=(data.rows||[]).find(r=>r.group===group&&r.kind==='Voltage'&&r.name.toLowerCase()===name.toLowerCase()&&valid(r.value)&&r.value>0&&r.value<3);
    if(row)return row;
   }
  }
  return null;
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
   gpuPowerLimit:data.gpuPower, gpuCore:data.gpuClock, gpuTempLimit:data.gpuTemp, cpuCore:data.cpuClock,
   gpuFan:read('gpu','Control','GPU Fan','GPU Fan #1','GPU Fan 1'), gpuMemory:read('gpu','Clock','GPU Memory','GPU Memory Clock'),
   gpuVoltage:data.gpuCoreVoltage,
   cpuFan:read('board','Control','CPU Fan','CPU FAN','CPU_FAN'),
   cpuVoltage:vcore()?.value,
   ramClock:read('ram','Clock','Memory Clock','DRAM Clock'),ramVoltage:read('board','Voltage','DRAM Voltage','VDIMM'),
   ramFan:read('board','Control','DIMM Fan','DRAM Fan','RAM Fan')
  };
  if($('openVoltageTool')){
   const sensor=vcore();
   $('probeVoltage').disabled=active||busy||dirty()||paused;
   $('openVoltageTool').disabled=active||busy;
   $('compareV').disabled=!reference&&(!sensor||paused);
   $('compareV').textContent=reference?'Сброс замера':'Сравнить';
   $('compareV').title='Зафиксировать текущее напряжение. Сравнивайте при одинаковой нагрузке.';
   $('voltageDelta').textContent=!reference?'':!sensor||sensor.id!==reference.id?'Исходный датчик недоступен':
    'Было '+val(reference.value,'В',3)+' · '+(paused?'Пауза':('Разница '+val((sensor.value-reference.value)*1000,'мВ')));
   $('cpuVoltageValue').textContent=sensor?val(sensor.value,'В',3):'—';
  }
  for(const f of schema){
   const el=$(f.id+'Reading'),n=actual[f.id];
   const reading=val(n,f.unit,f.unit==='В'?3:0);
   const atLimit=f.id==='gpuTempLimit'&&!data.nvidia&&applied[f.id]!=null&&valid(n)&&n>=applied[f.id];
   el.classList.toggle('limitReached',atLimit);
   el.textContent=valid(n)?(paused?'Пауза ':atLimit?'⚠ ':'Сейчас ')+reading:'';
   if(f.id==='cpuVoltage'&&$('openVoltageTool')&&valid(n))el.textContent=(paused?'Пауза · ':'Датчик · ')+vcore().name;
   if(f.id==='cpuVoltage'&&!$('openVoltageTool')&&valid(n)&&!demo)el.textContent=vcore().name+' · '+reading;
   el.title=valid(n)?'По датчику — '+reading:'';
   if(!demo&&data.nvidia){
    if(f.id==='gpuVoltage'&&!$(f.id)){
     $(f.id+'Value').textContent=valid(n)?reading:'—';
     el.textContent=valid(n)?(paused?'Пауза · ':'')+'LibreHardwareMonitor':'';
    }
    if(f.id==='gpuTempLimit'){
     const t=data.nvThermal;
     if(!$(f.id)){
      $(f.id+'Value').textContent=valid(t?.target)?val(t.target,'°C'):'—';
      el.textContent=valid(t?.target)?'NVML · Acoustic':'';
      el.title='';
     }
     if(valid(t?.gpuMaxMargin))el.textContent+=(el.textContent?' · ':'')+'GPU Max T.Limit '+val(t.gpuMaxMargin,'°C');
     if(valid(t?.gpuMax))el.textContent+=(el.textContent?' · ':'')+'GPU Max '+val(t.gpuMax,'°C');
     if(t?.driver)el.title+=' NVIDIA '+t.driver;
    }
   }else if(!demo&&!$(f.id)&&['gpuVoltage','gpuTempLimit'].includes(f.id))$(f.id+'Value').textContent='—';
  }
 }
 return {receive,updateReadings};
})();
