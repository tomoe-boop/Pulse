/* Only included in the offline demo, never in the Windows program. */
(()=>{
 let tick=0,seed=332;
 const random=()=>((seed=seed*16807%2147483647)/2147483647);
 window.sample=()=>{
  const t=tick++,sin=Math.sin,round=Math.round;
  const cpuLoad=round(30+7*sin(t*.4)+4*sin(t*1.1)+12*random()+(t%23<3?15:0));
  const gpuLoad=round(14+4*sin(t*.55)+6*random()+(t%19<4?9:0));
  const ramLoad=59+sin(t*.19)*3+sin(t*.73)+random()*1.7;
  const cpuTemp=round(44+cpuLoad*.28+sin(t*.56)*3), gpuTemp=round(39+gpuLoad*.22+sin(t*.33)*2), ramTemp=round(36+sin(t*.14));
  const cpuClock=round(4130+430*random()),cpuPower=round(cpuLoad*1.35+15),gpuClock=round(1710+random()*210),gpuPower=round(30+gpuLoad*1.3);
  const used=ramLoad*.32,down=9+random()*14+sin(t*.45)*6+(t%10===0?13:0),up=2+random()*5+sin(t*.6)*1.3;
  const cpuName='AMD Ryzen 7 7800X3D',gpuName='NVIDIA GeForce RTX 4070 Ti',ramName='32 ГБ DDR5-6000';
  const rows=[];
  const add=(g,d,n,k,v)=>rows.push({id:g+n,group:g,device:d,name:n,kind:k,value:v});
  for(let [g,d,l,c,p,a] of [['cpu',cpuName,cpuLoad,cpuClock,cpuPower,cpuTemp],['gpu',gpuName,gpuLoad,gpuClock,gpuPower,gpuTemp]]){
   add(g,d,'Температура','Temperature',a);add(g,d,'Нагрузка','Load',l);add(g,d,'Частота','Clock',c);add(g,d,'Мощность','Power',p)
  }
  for(let i=1;i<=8;i++)add('cpu',cpuName,'Ядро '+i,'Temperature',cpuTemp-2+round(3*sin(t*.31+i)));
  const gpuFanRpm=round(1000+gpuLoad*12),hotspot=gpuTemp+9;
  add('gpu',gpuName,'Вентилятор','Fan',gpuFanRpm);
  add('ram',ramName,'Занято','Data',used);add('ram',ramName,'Нагрузка','Load',ramLoad);
  for(let i=0;i<2;i++)add('ram',ramName,'DIMM '+(i+1),'Temperature',ramTemp-i);
  add('disk','NVMe SSD','Температура','Temperature',41+round(2*sin(t*.1)));
  add('board','Материнская плата','Вентилятор процессора','Fan',round(930+cpuLoad*7));
  add('net','Ethernet','Приём','Mbps',down);add('net','Ethernet','Отправка','Mbps',up);
  return {cpuName,gpuName,ramName,cpuTemp,gpuTemp,ramTemp,cpuLoad,gpuLoad,ramLoad,cpuClock,gpuClock,cpuPower,gpuPower,gpuFanRpm,hotspot,total:32,used,down,up,rows,uptime:11524+t,
  volumes:[{name:'C:',used:284,total:476},{name:'D:',used:412,total:953}],
  info:{'Компьютер':'PULSE-DEMO','Операционная система':'Windows 11 Pro','Ядра / потоки':'8 / 16','Материнская плата':'B650 GAMING X AX','Модули памяти':'2','Драйвер PawnIO':'Деморежим'}};
 }
})();
