// Presentation and commands only. Pulse.exe owns all allocations, workloads and limits.
const nativeStress=(()=>{
 const tabs=all('#targets button'), modes=all('#cpuModes button');
 const threads=$('loadThreads'),amount=$('loadAmount'),cycles=$('loadCycles'),units=$('loadUnit');
 let target='gpu',cpuMode='fft',busy=false,limits=null,result=null,requested=null;
 const active=()=>target!=='gpu', ram=()=>target==='ram';
 const statuses={running:'Тест идёт',done:'Завершено',stopped:'Остановлено',hidden:'Окно скрыто.',
  cpuStale:'Нет нового замера ЦП. Проверьте обновление датчиков.',
  cpuMissing:'Нет температуры ЦП. Проверьте PawnIO и права администратора.',
  sensor:'Нужны свежие показания температуры ЦП.',cpuHot:'Достигнут предел температуры ЦП.',
  ramHot:'Достигнут предел температуры ОЗУ.',ramLost:'Потерян датчик ОЗУ.',
  memory:'Недостаточно свободной памяти. Уменьшите объём.',failure:'Ошибка вычислений или запуска потока.',
  disconnected:'Потеряна связь с окном.',invalid:'Проверьте параметры теста и мониторинг.',limit:'Достигнут лимит времени.'};
 const patterns={fft:'Small FFT',mixed:'Mixed',ones:'Walking Ones',zeros:'Walking Zeros',random:'Xorshift64',checker:'Checkerboard',copy:'Block Copy'};
 const percent=()=>units.value==='percent';
 const heat=x=>val(temp(x),'°'+unit);
 const free=()=>valid(data.total)&&valid(data.used)?Math.max(0,Math.floor((data.total-data.used)*1024)):(limits?.free??0);
 const size=()=>percent()?Math.floor(free()*Number(amount.value)/100):Number(amount.value);
 const options=()=>({mode:ram()?'ram':cpuMode,threads:+threads.value,seconds:ram()?1800:+$('loadDuration').value,
  amount:ram()?size():1,percent:!ram()&&percent(),cycles:ram()?Number(cycles.value):1});
 function warning(){
  if(!host||demo)return 'Предпросмотр. Для запуска откройте Pulse.exe в Windows.';
  if(paused)return 'Возобновите мониторинг, чтобы запустить тест.';
  if(!limits||!(data.cpuTemp>0))return statuses.sensor;
  if(data.cpuTemp>=85)return statuses.cpuHot;
  if(ram()){
   if(data.ramTemp>=65)return statuses.ramHot;
   if(!amount.checkValidity()||!cycles.checkValidity())return statuses.invalid;
   if(size()<1||size()>Math.min(free()-512,free()*.9))return statuses.memory;
  }
  return '';
 }
 function draw(){
  const last=result?.target===target?result.state:null;
  if(!active())return;
  $('loadState').textContent=last?statuses[last.status]||'—':busy?'Запуск…':'Готово';
  $('loadElapsed').textContent=time(Math.floor(last?.elapsed||0)).slice(3);
  $('loadBar').style.width=pct((last?.progress||0)*100)+'%';
  $('loadSpeed').textContent=val(last?.speed,ram()?'ГБ/с':'GFLOPS',2);
  $('loadCycle').textContent=last?.cycle??'—';
  $('loadPattern').textContent=patterns[last?.pattern]||'—';
  $('loadErrors').textContent=last?.errors??0;
  $('loadErrors').classList.toggle('hasErrors',last?.errors>0);
  $('loadErrorDetail').textContent=last?.last||'';
  $('nativeLog').hidden=busy||!last?.final||!last?.mode;
  $('loadBackend').textContent=ram()?(last?.bytes?val(last.bytes/1048576,'МБ'):'NativeMemory'):(limits?.backend||'AVX2 / Vector<T>');
 }
 function refresh(){
  if(!active())return;
  $('loadModel').textContent=data[target+'Name']||'—';
  $('loadHeat').textContent=heat(data.cpuTemp);
  $('loadSecond').textContent=ram()?heat(data.ramTemp):val(data.cpuLoad,'%');
  $('threadValue').textContent=threads.value+' / '+threads.max;
  $('freeMemory').textContent=busy?'':'≈ '+val(size(),'МБ')+' · '+val(free(),'МБ')+' свободно';
  $('loadLimit').textContent='Автостоп · CPU '+heat(85)+(ram()?' · RAM '+heat(65)+' · 30 мин':'')+' · Esc';
  const note=warning();
  $('loadWarning').textContent=busy?'':note||(ram()&&!(data.ramTemp>0)?'Датчик ОЗУ недоступен. Контроль нагрева только по ЦП.':'');
  $('nativeStart').disabled=busy||!!note;
 }
 function lock(on){
  busy=on;
  $('nativeStart').hidden=on;$('nativeStop').hidden=!on;
  $('settings').disabled=on;
  $('nativeStop').disabled=false;
  for(const el of [...tabs,...modes,threads,amount,cycles,units,$('loadDuration')])el.disabled=on;
  $('nativePanel').classList.toggle('working',on);
 }
 function select(id){
  if(busy||$('stress').classList.contains('running'))return;
  if(target===id)return;
  target=id;
  for(const tab of tabs)tab.setAttribute('aria-pressed',String(tab.dataset.target===id));
  $('gpuPanel').hidden=active();$('nativePanel').hidden=!active();
  if(!active()){stress.refresh();return}
  $('nativePanel').style.setProperty('--color','var(--'+id+')');
  $('cpuConfig').hidden=ram();$('ramConfig').hidden=!ram();
  $('loadTitle').textContent=ram()?'Проверка памяти':'Нагрузка на процессор';
  $('loadDevice').textContent=groups[id];
  $('secondLabel').textContent=ram()?'Температура ОЗУ':'Нагрузка ЦП';
  $('loadArt').innerHTML=hardwareArt(id,'stressArt');
  draw();refresh();
 }
 function stop(){
  $('loadConfirm').close();
  if(!busy)return;
  $('nativeStop').disabled=true;
  send('load-stop');
 }
 function receive(s){
  if(s.type==='load-limits'){
   const first=!limits;
   limits=s;threads.max=s.threads;
   if(first)threads.value=s.threads;
  }else{
   if(!s.final)send('load-alive');
   result={target,state:s};
   if(s.final)lock(false);
  }
  draw();refresh();
 }
 for(const tab of tabs)tab.onclick=()=>select(tab.dataset.target);
 for(const b of modes)b.onclick=()=>{
  cpuMode=b.dataset.cpu;
  for(const m of modes)m.setAttribute('aria-pressed',String(b===m));
  draw();
 };
 units.onchange=()=>{
  amount.max=percent()?'90':'2147483647';
  amount.value=percent()?80:Math.max(1,Math.floor(free()*.8));
  refresh();
 };
 for(const el of [threads,amount,cycles])el.oninput=refresh;
 $('nativeStart').onclick=()=>{
  if(warning()||busy)return;
  requested=options();
  $('loadSummary').textContent=(ram()?val(requested.amount,'МБ')+' × '+requested.cycles:patterns[cpuMode]+' · '+requested.seconds+' сек')+' · '+threads.value+' потоков';
  $('loadCaution').textContent=$('loadLimit').textContent+(ram()&&!(data.ramTemp>0)?' · '+$('loadWarning').textContent:'');
  $('loadConfirm').showModal();
 };
 $('loadGo').onclick=()=>{
  $('loadConfirm').close();
  if(!requested||busy||page!=='stress'||!active()||warning()||document.hidden)return;
  if(ram()&&requested.amount>Math.min(free()-512,free()*.9)){
   requested=null;
   $('loadWarning').textContent=statuses.memory;
   return;
  }
  result=null;lock(true);draw();refresh();
  send('load-start:'+JSON.stringify(requested));requested=null;
  $('nativeStop').focus();
 };
 $('loadCancel').onclick=()=>$('loadConfirm').close();
 $('nativeStop').onclick=stop;
 $('nativeLog').onclick=()=>send('load-log');
 document.addEventListener('keydown',e=>{if(e.key==='Escape'&&busy)stop()});
 document.addEventListener('visibilitychange',()=>{if(document.hidden)stop()});
 window.addEventListener('pagehide',stop);
 if(demo){threads.max=navigator.hardwareConcurrency||1;threads.value=threads.max}
 return {active,refresh,receive,stop};
})();
