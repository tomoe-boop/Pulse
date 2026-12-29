// WebGL 2 renderer. One offscreen target, one batch in flight. No CPU rendering fallback.
const GpuEngine=(()=>{
 const header=`#version 300 es
precision highp float;
precision highp int;
uniform float time;
uniform vec2 size;
uniform uint seed;
mat2 rot(float a){float c=cos(a),s=sin(a);return mat2(c,s,-s,c);}
`;
 const plane=`void main(){
  gl_Position=vec4(gl_VertexID==1?3.:-1.,gl_VertexID==2?3.:-1.,0.,1.);
 }`;
 const sky=`out vec4 color;
 void main(){
  vec2 p=(gl_FragCoord.xy-.5*size)/size.y;
  vec3 c=mix(vec3(.03,.014,.065),vec3(.39,.075,.025),smoothstep(-.7,.6,p.x-p.y));
  c+=vec3(.68,.21,.019)*exp(-6.*abs(length(p)-.38));
  c+=vec3(.05,.13,.31)*exp(-6.*length(p+vec2(.32,-.1)));
  color=vec4(c,1.);
 }`;
 // A tessellated torus with 40 displaced shells. Each strand shares a root
 // across layers; its direction changes with the simulated airflow.
 const torus=`out vec2 uv;out vec3 normal;out float layer;
 void main(){
  uv=vec2(gl_VertexID%161, gl_VertexID/161)/vec2(160,80);
  float a=uv.x*6.2831853,b=uv.y*6.2831853;
  layer=float(gl_InstanceID)/39.;
  vec3 n=vec3(cos(a)*cos(b),sin(a)*cos(b),sin(b));
  vec3 v=.68*vec3(cos(a),sin(a),0.)+(.285+.114*layer)*n;
  v.xy+=.078*layer*layer*vec2(-sin(a),cos(a));
  mat2 r=rot(time*.44),tilt=rot(.66+.22*sin(time*.8)),spin=rot(.4*sin(time*.61)-.45);
  v.xy=r*v.xy;n.xy=r*n.xy;
  v.yz=tilt*v.yz;n.yz=tilt*n.yz;
  v.xy=spin*v.xy;n.xy=spin*n.xy;
  normal=n;
  gl_Position=vec4(v.xy*vec2(size.y/size.x,1.)*3.1,-v.z,3.55-.55*v.z);
 }`;
 const fur=`in vec2 uv;in vec3 normal;in float layer;out vec4 color;
 float hash(vec2 p){
  vec3 q=fract(p.xyx*vec3(.1031,.103,.0973));
  q+=dot(q,q.yzx+33.33);
  return fract((q.x+q.y)*q.z);
 }
 void main(){
  vec2 st=uv*vec2(940.,410.);
  float wave=sin(uv.y*31.416+uv.x*62.832+sin(uv.x*37.7)*1.6);
  st+=layer*layer*vec2(3.*wave,1.8*cos(time+uv.x*18.85));
  float h=hash(floor(st));
  if(layer>0. && (h<.16+.78*layer || length(fract(st)-.5)>.54-.24*layer))discard;
  vec3 n=normalize(normal);
  float key=max(0.,dot(n,normalize(vec3(.5,.8,.55))));
  float edge=pow(1.-abs(n.z),2.);
  vec3 dye=mix(vec3(.21,.045,.08),vec3(1.,.4,.08),smoothstep(-.95,.36,wave+.9*h));
  dye=mix(dye,vec3(1.,.81,.44),.7*smoothstep(.72,1.,wave)*h);
  vec3 light=vec3(.51,.32,.38)+key*vec3(1.05,1.,.83)+vec3(.38,.48,.96)*max(0.,-n.x);
  color=vec4((dye*light+edge*vec3(.84,.24,.07))*(.36+1.18*layer)*(.67+.66*h),1.);
 }`;
 // Integer workload on every pixel. A moving 16x16 tile stores exact bytes
 // for comparison with an independent JS implementation after GPU completion.
 const compute=`out vec4 color;uniform ivec2 tile;
 void main(){
  ivec2 xy=ivec2(gl_FragCoord.xy);
  uint x=uint(xy.x)+uint(xy.y)*4096u+seed;
  vec2 p=(2.*gl_FragCoord.xy-size)/size.y;
  float t=time*.36;
  vec3 a=normalize(vec3(p,1.6));vec3 sum=vec3(0.);
  for(int j=0;j<96;j++){
   x=(x^(x>>16u))*2246822519u+3266489917u;
   float f=float(j)*.027;
   vec3 q=a*(f+1.7);
   q.z-=1.95;
   q.xz=rot(t)*q.xz;
   q.xy=rot(t*.73)*q.xy;
   for(int k=0;k<4;k++)q+=.145*sin(q.yzx*(3.+float(k)*2.)+t+float(k));
   float d=abs(length(q)-.82);
   sum+=vec3(.03+.5*f,.65,.95)*(.00034/(.003+d*d*80.));
  }
  vec3 c=vec3(.018,.012,.06)+1.-exp(-sum*3.35);
  c+=.025*float(x&255u)/255.;
  if(all(greaterThanEqual(xy,tile))&&all(lessThan(xy,tile+16)))
    color=vec4(uvec4(x,x>>8u,x>>16u,x>>24u)&255u)/255.;
  else color=vec4(c,1.);
 }`;
 // Moving camera, repeated illuminated arches, a brushed-metal sphere and a
 // reflective tiled floor. Signed distance tracing plus one secondary ray.
 const scene=`out vec4 color;
 vec3 ball;
 vec2 field(vec3 p){
  vec2 hit=vec2(p.y+1.65,1.);
  vec3 q=p-ball;
  float r=length(q)-.92;
  if(r<hit.x)hit=vec2(r,2.);
  q.xz=rot(time*.65)*q.xz;
  q.xy=rot(.64)*q.xy;
  float ring=length(vec2(length(q.xz)-1.19,q.y))-.033;
  if(ring<hit.x)hit=vec2(ring,3.);
  vec3 b=p;b.z=mod(p.z+2.,4.)-2.;
  b.xy=rot(.12*sin(p.z*.41))*b.xy;
  float rib=abs(length(b.xy)-3.4);
  float arch=max(rib-.17,abs(b.z)-.23);
  if(arch<hit.x)hit=vec2(arch,4.);
  float neon=max(rib-.20,abs(b.z)-.045);
  if(neon<hit.x)hit=vec2(neon,5.);
  float wall=3.96-length(p.xy);
  if(wall<hit.x)hit=vec2(wall,6.);
  return hit;
 }
 vec3 norm(vec3 p){
  vec2 e=vec2(.0015,0);
  return normalize(vec3(field(p+e.xyy).x-field(p-e.xyy).x,
  field(p+e.yxy).x-field(p-e.yxy).x,field(p+e.yyx).x-field(p-e.yyx).x));
 }
 vec3 light(vec3 p){return mix(vec3(.12,.72,1.),vec3(1.,.18,.53),smoothstep(-2.,2.,p.x));}
 void main(){
  vec2 uv=(gl_FragCoord.xy-.5*size)/size.y;
  vec3 ro=vec3(.43*sin(time*.7),.12*sin(time*.54),time*2.);
  ball=vec3(.65*sin(time*.67),.2*cos(time*1.2),ro.z+4.4+.55*sin(time*.6));
  vec3 rd=normalize(vec3(uv,1.05));rd.xy=rot(.1*sin(time*.65))*rd.xy;
  vec3 col=vec3(0.),weight=vec3(1.);
  for(int bounce=0;bounce<2;bounce++){
   float dist=0.,glow=0.;vec3 p;vec2 h;
   for(int i=0;i<88;i++){
    p=ro+rd*dist;h=field(p);
    if(h.y==5.||h.y==3.)glow+=.008/(.04+abs(h.x));
    if(h.x<.0015||dist>42.)break;
    dist+=h.x*.87;
   }
   vec3 lit=light(p);
   col+=weight*(.062*glow*lit+vec3(.024,.068,.14)*(1.-exp(-.055*dist)));
   if(dist>42.||h.x>.002){col+=weight*vec3(.5,.8,1.);break;}
   vec3 n=norm(p),rr=reflect(rd,n);
   float rim=pow(max(0.,1.+dot(n,rd)),3.);
   float shine=.15;
   vec3 c=vec3(.016,.018,.036)+lit*.044;
   if(h.y==1.){
    vec2 grid=abs(fract(p.xz*.5)-.5);
    c+=lit*(.04+smoothstep(.488,.5,max(grid.x,grid.y))*.27);
    shine=.36+.43*rim;
   }else if(h.y==2.){
    c=vec3(.036,.024,.051)+lit*.22*rim;
    c+=lit*.72*pow(abs(sin((p.y-ball.y)*18.+time)),90.);
    shine=.83;
   }else if(h.y==3.||h.y==5.){c=lit*3.;shine=0.;}
   else if(h.y==6.)c+=.14*lit*pow(abs(sin(atan(p.y,p.x)*20.)),24.);
   c+=.45*lit*pow(max(0.,dot(rr,normalize(vec3(1.,1.,.4)))),28.);
   col+=weight*c;
   if(shine==0.)break;
   weight*=shine;ro=p+n*.009;rd=rr;
  }
  color=vec4(pow(1.-exp(-col*1.68),vec3(.77)),1.);
 }`;
 function create(canvas,mode){
  const gl=canvas.getContext('webgl2',{alpha:false,antialias:false,powerPreference:'high-performance',failIfMajorPerformanceCaveat:true});
  if(!gl)throw Error('WebGL 2 недоступен. Проверьте драйвер и аппаратное ускорение WebView2.');
  const debug=gl.getExtension('WEBGL_debug_renderer_info');
  const renderer=debug?gl.getParameter(debug.UNMASKED_RENDERER_WEBGL):'';
  const w=canvas.width,h=canvas.height;
  let main,back,indexCount,fence,probe,target,disposed=false;
  function program(vertex,fragment){
   const p=gl.createProgram();
   for(const [type,src] of [[gl.VERTEX_SHADER,vertex],[gl.FRAGMENT_SHADER,fragment]]){
    const sh=gl.createShader(type);
    gl.shaderSource(sh,header+src);gl.compileShader(sh);gl.attachShader(p,sh);gl.deleteShader(sh);
   }
   gl.linkProgram(p);
   if(!gl.getProgramParameter(p,gl.LINK_STATUS)){
    console.warn(gl.getProgramInfoLog(p));
    throw Error('Драйвер не смог собрать шейдер теста.');
   }
   gl.useProgram(p);
   const loc=name=>gl.getUniformLocation(p,name);
   gl.uniform2f(loc('size'),w,h);
   return {p,t:loc('time'),seed:loc('seed'),tile:loc('tile')};
  }
  function prepare(){
   if(w!==gl.drawingBufferWidth||h!==gl.drawingBufferHeight)throw Error('Разрешение недоступно.');
   // WebView may discard its back buffer on presentation. Keep the validation
   // tile in our own RGBA8 attachment until the corresponding fence signals.
   target=gl.createFramebuffer();
   gl.bindFramebuffer(gl.FRAMEBUFFER,target);
   function attachment(point,format){
    const rb=gl.createRenderbuffer();
    gl.bindRenderbuffer(gl.RENDERBUFFER,rb);
    gl.renderbufferStorage(gl.RENDERBUFFER,format,w,h);
    gl.framebufferRenderbuffer(gl.FRAMEBUFFER,point,gl.RENDERBUFFER,rb);
   }
   attachment(gl.COLOR_ATTACHMENT0,gl.RGBA8);
   if(mode==='fur')attachment(gl.DEPTH_ATTACHMENT,gl.DEPTH_COMPONENT24);
   if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE)
    throw Error('Не удалось выделить буфер видеокарты.');
   gl.disable(gl.DITHER);
   if(mode==='fur'){
    back=program(plane,sky);
    main=program(torus,fur);
    const idx=[];
    for(let j=0;j<80;j++)for(let i=0;i<160;i++){
     const a=j*161+i;idx.push(a,a+1,a+161,a+1,a+162,a+161);
    }
    indexCount=idx.length;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,gl.createBuffer());
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint16Array(idx),gl.STATIC_DRAW);
   }else main=program(plane,mode==='compute'?compute:scene);
   check();
  }
  function check(){
   if(gl.isContextLost()||gl.getError()!==gl.NO_ERROR)throw Error('Ошибка WebGL или потеря связи с видеокартой.');
  }
  function submit(t,seed,test,count=1){
   if(fence)throw Error('Предыдущий кадр ещё не завершён.');
   gl.bindFramebuffer(gl.FRAMEBUFFER,target);
   // Batch short renders to reduce idle time between browser event loop turns.
   // Always sample the final render of this batch.
   for(let pass=0;pass<count;pass++){
    if(back){
     gl.disable(gl.DEPTH_TEST);gl.useProgram(back.p);gl.drawArrays(gl.TRIANGLES,0,3);
     gl.clear(gl.DEPTH_BUFFER_BIT);gl.enable(gl.DEPTH_TEST);
    }
    gl.useProgram(main.p);gl.uniform1f(main.t,t+pass*.0001);
    if(back)gl.drawElementsInstanced(gl.TRIANGLES,indexCount,gl.UNSIGNED_SHORT,0,40);
    else{
     if(mode==='compute'){
      probe=test&&pass===count-1?{x:(seed*37)%(w-16),y:(seed*73)%(h-16),seed}:null;
      gl.uniform1ui(main.seed,seed);gl.uniform2i(main.tile,probe?.x??-20,probe?.y??-20);
     }
     gl.drawArrays(gl.TRIANGLES,0,3);
    }
   }
   gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null);
   gl.blitFramebuffer(0,0,w,h,0,0,w,h,gl.COLOR_BUFFER_BIT,gl.NEAREST);
   fence=gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE,0);
   gl.flush();
   if(!fence)throw Error('Не удалось проверить завершение кадра.');
  }
  function complete(){
   const status=gl.clientWaitSync(fence,0,0);
   if(status===gl.TIMEOUT_EXPIRED)return null;
   if(status===gl.WAIT_FAILED)throw Error('Видеокарта не подтвердила кадр.');
   gl.deleteSync(fence);fence=null;
   let errors=0;
   if(probe){
    const bytes=new Uint8Array(1024);
    gl.readPixels(probe.x,probe.y,16,16,gl.RGBA,gl.UNSIGNED_BYTE,bytes);
    for(let i=0;i<256;i++){
     let x=probe.x+i%16+(probe.y+(i>>4))*4096+probe.seed;
     for(let j=0;j<96;j++)x=(Math.imul(x^(x>>>16),2246822519)+3266489917)>>>0;
     for(let b=0;b<4;b++)if(bytes[i*4+b]!==((x>>>(8*b))&255)){errors++;break}
    }
   }
   check();
   return {errors,checked:probe?256:0};
  }
  function dispose(){
   if(disposed)return;
   disposed=true;
   gl.getExtension('WEBGL_lose_context')?.loseContext();
  }
  return {renderer,prepare,submit,complete,dispose};
 }
 return {create};
})();
