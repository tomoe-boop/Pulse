// The demo has previews only. Native snapshots are required for every live run.
const stress=(()=>{
 const modes={
  fur:{label:'Нагрев',name:'Огненный тор',description:'Непрерывная нагрузка',image:'@@fur.webp@@'},
  compute:{label:'Стабильность',name:'Плазма',description:'Сверка вычислений',image:'@@compute.webp@@'},
  scene:{label:'3D-бенчмарк',name:'Неоновый тоннель',description:'Пролёт и замер FPS',image:'@@scene.webp@@'}
 };
 const modesBox=$('workloads'),seconds=$('seconds'),resolution=$('resolution');
 const start=$('startTest'),cancel=$('stopTest'),confirm=$('testConfirm'),note=$('testNote');
 const metrics={gpuTemp:'Температура',gpuLoad:'Нагрузка',gpuClock:'Частота ядра',gpuPower:'Мощность',
  gpuFanRpm:'Вентилятор',hotspot:'Горячая точка'};
 let selected='fur',run=null,result=null,requested=false;
 modesBox.innerHTML=Object.entries(modes).map(([id,m])=>
  `<button data-mode="${id}" aria-pressed="false"><img alt=""><span><b>${m.label}</b><small>${m.description}</small></span>${icon('check')}</button>`).join('');
 $('testArt').innerHTML=hardwareArt('gpu','stressArt');
 $('testStats').innerHTML=Object.entries(metrics).map(([key,title])=>
  `<div><span>${title}</span><b id="live-${key}">—</b></div>`).join('');
 const duration=()=>Number(seconds.value);
 const clock=n=>time(Math.max(0,Math.floor(n))).slice(3);
 const units=n=>val(temp(n),'°'+unit);
 const names=s=>String(s||'').toLowerCase().replace(/\([rt]m?\)|[®™]/g,'').replace(/\b(nvidia|amd|intel|corporation)\b/g,'').replace(/[^a-z0-9]/g,'');
 function matches(renderer,model){
  if(!renderer||/swiftshader|llvmpipe|software|basic render|warp\b|virtualbox|vmware|parallels/i.test(renderer))return false;
  const adapter=renderer.replace(/^ANGLE \([^,]+,\s*/i,'').split(/\s+\(0x|\s+direct3d|,|\s+vs_/i)[0];
  const wanted=names(model);
  return /\d/.test(wanted)&&wanted.length>=5&&names(adapter)===wanted;
 }
 function unsafe(){
  if(demo||!host)return 'Предпросмотр. Для запуска откройте Pulse.exe в Windows.';
  if(paused)return 'Возобновите мониторинг, чтобы запустить тест.';
  if(background||document.hidden)return 'Окно скрыто.';
  if(!data.gpuId||!valid(data.gpuTemp)||data.gpuTemp<=0)return 'Нет прямого показания температуры ГП.';
  if(!data.gpuUnique)return 'Невозможно однозначно определить видеокарту для контроля температуры.';
  if(run&&(data.gpuId!==run.id||data.gpuName!==run.name))return 'Изменилась видеокарта.';
  const age=Date.now()-data.gpuStamp;
  if(!valid(age)||age<0||age>3000)return 'Нет свежих показаний датчиков ГП.';
  if(data.gpuTemp>=80)return 'Температура ГП достигла '+units(80)+'.';
  if(data.hotspot>=95)return 'Горячая точка достигла '+units(95)+'.';
  if(data.gpuMemoryTemp>=96)return 'Видеопамять достигла '+units(96)+'.';
  if(run&&run.hadHotspot&&!(data.hotspot>0))return 'Потерян датчик горячей точки.';
  if(run&&run.hadMemory&&!(data.gpuMemoryTemp>0))return 'Потерян датчик видеопамяти.';
  return '';
 }
 function drawTrace(){
  const end=points.at(-1)?.t??0;
  let markup='<path d="M0 4H340M0 33H340M0 62H340" stroke="var(--grid)" stroke-dasharray="3 5"/>';
  for(const [key,color] of [['gpuLoad','gpu'],['gpuTemp','accent']]){
   let d='',pen=false;
   for(const p of points){
    if(p.t<end-60000)continue;
    if(p.gap)pen=false;
    if(!valid(p[key])){pen=false;continue}
    d+=(pen?'L':'M')+((p.t-end+60000)*340/60000).toFixed(2)+' '+(62-pct(p[key])*.58).toFixed(2);
    pen=true;
   }
   if(d)markup+='<path d="'+d+'" stroke="var(--'+color+')" stroke-width="2" fill="none" stroke-linejoin="round"/>';
  }
  $('testTrace').innerHTML=markup;
 }
 function setPosters(images){
  for(const button of modesBox.children){
   const id=button.dataset.mode;
   if(images?.[id])modes[id].image=images[id];
   if(modes[id].image)button.querySelector('img').src=modes[id].image;
  }
  if(modes[selected].image)$('poster').src=modes[selected].image;
 }
 function refresh(){
  if(page==='stress'&&!modes.fur.image&&!requested){
   requested=true;send('stress-posters');
  }
  $('testGpu').textContent=data.gpuName||'Определяем устройство…';
  const values=[units(data.gpuTemp),val(data.gpuLoad,'%'),val(data.gpuClock,'МГц'),
   val(data.gpuPower,'Вт'),val(data.gpuFanRpm,'об/мин'),units(data.hotspot)];
  Object.keys(metrics).forEach((key,i)=>$('live-'+key).textContent=values[i]);
  $('compactSensors').textContent=values[0]+' · '+values[1];
  $('gpuLimit').textContent='Автостоп · ГП '+units(80)+' · горячая точка '+units(95)+' · память '+units(96);
  drawTrace();
  const reason=unsafe();
  if(run&&reason){stop(reason);return}
  start.disabled=!!reason;
  start.title=reason;
  if(!run){
   const warning=result?.startsWith(reason)?'':reason;
   note.textContent=[result,warning].filter(Boolean).join(' ')||'Сохраните работу перед запуском. Остановить тест можно клавишей Esc.';
  }
 }
 function choose(id){
  if(run)return;
  selected=id;result=null;$('gpuReport').hidden=true;
  for(const b of modesBox.children)b.setAttribute('aria-pressed',String(b.dataset.mode===id));
  if(modes[id].image)$('poster').src=modes[id].image;
  $('sceneTitle').textContent=modes[id].name;
  $('phase').textContent='Предпросмотр';
  $('speed').textContent='WebGL 2';
  $('progressBar').style.width='0%';
  $('elapsed').textContent='00:00 / '+clock(duration());
  note.removeAttribute('data-warning');
  refresh();
 }
 function lock(on){
  start.hidden=on;cancel.hidden=!on;
  for(const tab of all('#targets button'))tab.disabled=on;
  $('settings').disabled=on;
  for(const b of [...modesBox.children,seconds,resolution])b.disabled=on;
  $('stress').classList.toggle('running',on);
 }
 function sample(){
  if(!run)return;
  if(data.gpuId!==run.id||data.gpuName!==run.name)return;
  if(valid(data.gpuTemp))run.peak=Math.max(run.peak,data.gpuTemp);
  run.hadHotspot ||= data.hotspot>0;
  run.hadMemory ||= data.gpuMemoryTemp>0;
 }
 const plural=new Intl.PluralRules('ru');
 const frameForms={one:'кадр',few:'кадра',many:'кадров',other:'кадра'};
 function numbers(r){
  const values=[r.frames+' '+frameForms[plural.select(r.frames)],'пик '+units(r.peak)];
  if(selected==='compute')values.push('проверок: '+r.checked,'ошибок: '+r.errors);
  return values.join(' · ');
 }
 function stop(reason,finished=false){
  if(confirm.open)confirm.close();
  if(!run)return;
  const r=run;run=null;
  clearTimeout(r.timer);
  const elapsed=(performance.now()-r.started)/1000;
  try{r.engine.dispose()}catch{}
  $('renderTarget').replaceChildren();$('poster').hidden=false;
  lock(false);
  $('phase').textContent=finished?'Завершено':'Остановлено';
  $('elapsed').textContent=clock(Math.min(duration(),elapsed))+' / '+clock(duration());
  $('progressBar').style.width=pct(elapsed*100/duration())+'%';
  $('speed').textContent=r.frames?'Ø '+fmt(r.frames/elapsed,1)+' FPS':'—';
  result=[reason,r.frames?numbers(r):''].filter(Boolean).join(' · ');
  const report=['Pulse GPU | '+new Date().toISOString(),r.name,selected+' | '+resolution.value+' px',
   'Elapsed='+elapsed.toFixed(2)+' s | Frames='+r.frames+' | Peak='+r.peak+' °C',
   selected==='compute'?'Checks='+r.checked+' | Errors='+r.errors:'Visual workload only. No numerical verification.',
   finished?'Completed':'Stopped · '+reason].join('\r\n');
  $('gpuReport').hidden=!host||demo;
  $('gpuReport').onclick=()=>send('gpu-report:'+report);
  note.dataset.warning=String(!finished);
  refresh();
 }
 function tick(){
  const r=run;
  if(!r)return;
  try{
   const now=performance.now(),durationMs=duration()*1000;
   const reason=unsafe();
   if(reason){stop(reason);return}
   if(r.pending){
    const sample=r.engine.complete();
    if(!sample){
     if(now-r.sent>3000){stop('ГП не подтвердил кадр за 3 секунды.');return}
     r.timer=setTimeout(tick,4);return;
    }
    r.frames+=r.batch;r.checked+=sample.checked;r.errors+=sample.errors;
    if(r.errors){stop('Результат ГП отличается от расчёта ЦП.');return}
    const latency=now-r.sent;
    if(latency<7&&r.batch<8)r.batch++;
    if(latency>16&&r.batch>1)r.batch=Math.ceil(r.batch/2);
   }
   const elapsed=now-r.started;
   if(elapsed>=durationMs){
    if(!r.frames||(selected==='compute'&&!r.checked))stop('Недостаточно данных.');
    else stop('',true);
    return;
   }
   if(now-r.lastPaint>=500){
    $('speed').textContent=fmt((r.frames-r.prev)*1000/(now-r.lastPaint),1)+' FPS';
    $('elapsed').textContent=clock(elapsed/1000)+' / '+clock(duration());
    $('progressBar').style.width=pct(elapsed*100/durationMs)+'%';
    note.textContent=numbers(r);
    r.prev=r.frames;r.lastPaint=now;
   }
   const test=now>=r.nextCheck;
   if(test)r.nextCheck=now+1000;
   r.sent=now;r.pending=true;
   r.engine.submit(elapsed/1000,r.frames+1,test,r.batch);
   r.timer=setTimeout(tick,4);
  }catch(e){stop(e.message)}
 }
 function begin(){
  if(run||page!=='stress'||nativeStress.active()||unsafe()){refresh();return}
  const canvas=document.createElement('canvas');
  canvas.width=+resolution.value;canvas.height=canvas.width*9/16;
  let engine;
  try{
   engine=GpuEngine.create(canvas,selected);
   if(!matches(engine.renderer,data.gpuName))
    throw Error('WebView2 не подтвердил аппаратный рендеринг на выбранной карте. '+(engine.renderer||''));
   engine.prepare();
   if(unsafe())throw Error(unsafe());
  }catch(e){
   engine?.dispose();result=e.message;note.dataset.warning='true';refresh();return;
  }
  const now=performance.now();
  run={engine,id:data.gpuId,name:data.gpuName,peak:data.gpuTemp,started:now,lastPaint:now,prev:0,frames:0,
   nextCheck:0,errors:0,checked:0,batch:1};
  sample();result=null;$('gpuReport').hidden=true;lock(true);
  note.removeAttribute('data-warning');note.textContent='Подготовка первого кадра…';
  $('speed').textContent='—';$('phase').textContent='Тест идёт';
  $('elapsed').textContent='00:00 / '+clock(duration());
  $('progressBar').style.width='0%';
  $('renderTarget').replaceChildren(canvas);$('poster').hidden=true;
  canvas.addEventListener('webglcontextlost',()=>{if(run?.engine===engine)stop('Потеряно соединение с ГП.')});
  cancel.focus({preventScroll:true});
  if($('viewport').getBoundingClientRect().bottom>innerHeight-70)$('viewport').scrollIntoView();
  tick();
 }
 for(const button of modesBox.children)button.onclick=()=>choose(button.dataset.mode);
 seconds.onchange=resolution.onchange=()=>choose(selected);
 start.onclick=()=>{
  if(unsafe()){refresh();return}
  $('testSummary').textContent=[data.gpuName,modes[selected].label,resolution.selectedOptions[0].text,clock(duration())].join(' · ');
  confirm.showModal();
 };
 $('cancelTest').onclick=()=>confirm.close();
 $('confirmTest').onclick=()=>{confirm.close();begin()};
 cancel.onclick=()=>stop('Остановлено вручную');
 document.addEventListener('keydown',e=>{if(e.key==='Escape'&&run)stop('Остановлено вручную')});
 document.addEventListener('visibilitychange',()=>{if(document.hidden)stop('Окно скрыто')});
 window.addEventListener('pagehide',()=>stop('Окно закрыто'));
 setPosters();choose(selected);
 return {sample,refresh,stop,setPosters};
})();
