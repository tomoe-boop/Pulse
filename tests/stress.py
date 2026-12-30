"""Run shaders on a software adapter and exercise the WebView2 controller with test telemetry."""
import base64
import os
from pathlib import Path
from shutil import which
from playwright.sync_api import sync_playwright

root = Path(__file__).resolve().parents[1]
html = (root / 'artifacts/Pulse-Demo.html').read_text('utf-8')
stub = """window.messages=[];window.chrome??={};window.chrome.webview={
 addEventListener:(k,cb)=>window.postSample=d=>cb({data:d}),
 postMessage:s=>window.messages.push(s)};"""
native = html.replace((root / 'demo.js').read_text('utf-8'), stub)
art = {}
for key in ('rotors', 'haloFans', 'trioFans', 'fur', 'compute', 'scene'):
    image = (root / 'ui' / (key + '.webp')).read_bytes()
    art[key] = 'data:image/webp;base64,' + base64.b64encode(image).decode()
    native = native.replace(art[key], '')
assert len(native.encode('utf-16-le')) < 2*1024*1024
print('Initial document size', len(native.encode('utf-16-le')))
# Only in the isolated test document. The application rejects software rendering.
native = native.replace('failIfMajorPerformanceCaveat:true', 'failIfMajorPerformanceCaveat:false')

with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=None if os.getenv('GITHUB_ACTIONS') else which('chromium'),
        args=['--enable-unsafe-swiftshader', '--use-angle=swiftshader'])
    # Compile and draw in isolation, without the dashboard's charts and animations.
    shader = browser.new_page()
    shader.add_script_tag(content=(root/'ui/gpu-engine.js').read_text('utf-8').replace(
        'failIfMajorPerformanceCaveat:true','failIfMajorPerformanceCaveat:false'))
    for mode in ['fur', 'compute', 'scene', 'fault']:
        counts, colors = shader.evaluate("""async mode=>{
          const c=document.createElement('canvas');c.width=192;c.height=108;
          const e=GpuEngine.create(c,mode==='fault'?'compute':mode);
          if(!/swiftshader/i.test(e.renderer))throw Error('Software adapter required');
          e.prepare();e.submit(1.3,25,true,mode==="fur"?1:2);
          const gl=c.getContext('webgl2');
          if(mode==='fault'){
            const read=gl.readPixels.bind(gl);
            gl.readPixels=(...args)=>{read(...args);args.at(-1)[0]^=1};
          }
          // Read before yielding. The compositor may recycle a non-preserved
          // drawing buffer on the very next turn. This also flushes SwiftShader.
          const bytes=new Uint8Array(c.width*c.height*4);
          const start=performance.now();
          gl.readPixels(0,0,c.width,c.height,gl.RGBA,gl.UNSIGNED_BYTE,bytes);
          let result;
          while(!(result=e.complete())){
            if(gl.isContextLost() || performance.now()-start>60000)
              throw Error(mode+' fence timeout: '+e.renderer+', GL '+gl.getError()+', lost='+gl.isContextLost());
            await new Promise(r=>setTimeout(r,10));
          }
          e.dispose();return [result,new Set(bytes).size];
        }""", mode)
        assert colors > 60, (mode, colors)
        assert counts['checked'] == (256 if mode in ['compute', 'fault'] else 0), counts
        assert counts['errors'] == (1 if mode == 'fault' else 0), counts
        print(mode, counts, colors)

    shader.close()
    page = browser.new_page(viewport={'width': 1024, 'height': 720})
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))
    page.set_content(native)
    assert page.evaluate('messages.includes("ready") && !messages.includes("stress-posters")')
    assert page.is_visible('#gpu .still')
    page.evaluate('rotors=>postSample({type:"fans",rotors})', art.pop('rotors'))
    page.click('#settings')
    page.click('[data-model="trio"]')
    page.evaluate('rotors=>postSample({type:"fans",model:"halo",rotors})',art.pop('haloFans'))
    assert page.get_attribute('#gpu .rotorSheet','href') is None
    page.evaluate('rotors=>postSample({type:"fans",model:"trio",rotors})',art.pop('trioFans'))
    assert page.get_attribute('#gpu .rotorSheet','href')
    page.click('#close')
    page.emulate_media(reduced_motion='no-preference')
    assert page.evaluate('''() => ['#gpu .rotorSheet','#ram .ledStrip'].every(selector =>
        document.querySelector(selector).getAnimations().some(a=>a.playState==='running'))''')
    page.emulate_media(reduced_motion='reduce')
    page.wait_for_selector('[data-motion="off"]')
    assert page.is_visible('#gpu .still') and not page.is_visible('#gpu .rotorSheet')
    page.click('[data-page=stress]')
    page.click('[data-mode=compute]')
    assert page.evaluate('messages.includes("stress-posters")')
    page.evaluate('art=>postSample({type:"posters",...art})', art)
    page.evaluate('document.querySelector("#poster").decode()')
    assert page.get_attribute('#poster', 'src') == art['compute']
    page.evaluate("""()=>{
      // Keep the simulated sensor clock independent of software shader compilation time.
      const fixed=Date.now();Date.now=()=>fixed;
      window.feed=(options={})=>postSample({
        gpuName:'NVIDIA GeForce RTX 5060 Ti',gpuUnique:true,gpuId:'gpu/1',
        gpuStamp:Date.now(),gpuTemp:52,gpuLoad:85,gpuClock:2050,
        hotspot:66,gpuMemoryTemp:72,gpuPower:160,gpuFanRpm:1300,rows:[],...options});
      feed({gpuTemp:null});
    }""")
    assert page.is_disabled('#startTest')
    assert page.evaluate('messages.includes("stress-open")')
    for overrides in ['{gpuUnique:false}', '{gpuStamp:Date.now()-4000}', '{gpuTemp:80}',
                      '{hotspot:95}', '{gpuMemoryTemp:96}']:
        page.evaluate('feed(' + overrides + ')')
        assert page.is_disabled('#startTest'), overrides

    def begin():
        page.evaluate('feed()')
        page.click('#startTest')
        assert page.is_visible('#testConfirm') and not page.locator('#renderTarget canvas').count()
        page.click('#confirmTest')

    begin()
    assert 'WebView2' in page.inner_text('#testNote')
    assert not page.locator('#renderTarget canvas').count()
    page.evaluate("""()=>{
      // Exercise UI lifecycle on a deterministic clock after testing real shader output above.
      window.disposals=0;window.submits=0;window.now=0;window.stall=false;
      Object.defineProperty(performance,'now',{value:()=>now});
      GpuEngine.create=()=>({
        renderer:'ANGLE (NVIDIA, NVIDIA GeForce RTX 5060 Ti (0x00002D04) Direct3D11 vs_5_0 ps_5_0, D3D11)',
        prepare(){},submit(){submits++},complete(){return stall?null:{errors:0,checked:256}},
        dispose(){disposals++}
      });
    }""")
    for n, (action, reason) in enumerate([
        ('feed({gpuTemp:80})','Температура ГП'), ('feed({gpuStamp:1})','свежих показаний'),
        ('feed({hotspot:null})','Потерян датчик'), ('feed({gpuId:"gpu/2"})','видеокарта'),
        ('escape','вручную'), ('document.querySelector("#stopTest").click()','вручную'),
        ('postSample({type:"background",hidden:true})','свёрнуто'),
        ('timeout','за 3 секунды'), ('finish','проверок'),
        ('navigate("system")','вышли')], 1):
        print(n, action)
        begin()
        assert page.is_visible('#stopTest') and page.is_disabled('#resolution'), page.inner_text('#testNote')
        if n == 1:
            page.wait_for_timeout(80)
            assert page.evaluate('submits') >= 2
            assert page.locator('#stopTest').bounding_box()['y'] < 720
            assert '1300' in page.inner_text('#live-gpuFanRpm').replace('\u00a0','')
        if n == 6:
            for w,h in [(800,640),(500,430),(350,400)]:
                page.set_viewport_size({'width':w,'height':h})
                box = page.locator('#stopTest').bounding_box()
                assert 0 < box['y'] and box['y']+box['height'] <= h and box['x']+box['width'] <= w, box
                assert page.is_visible('#compactSensors')
            page.set_viewport_size({'width':1024,'height':720})
        if action in ('finish', 'timeout'):
            page.evaluate("stall=true;now+=3100" if action=='timeout' else "now+=60000")
            page.wait_for_selector('#stopTest',state='hidden',timeout=3000)
            assert (page.inner_text('#phase')=='Завершено') == (action=='finish')
            page.evaluate('stall=false')
        elif action == 'escape':
            page.keyboard.press('Escape')
        else:
            page.evaluate(action)
        assert page.evaluate('disposals') == n
        if action == "finish":
            page.click("#gpuReport")
            assert page.evaluate("messages.at(-1).startsWith('gpu-report:Pulse GPU') && messages.at(-1).includes('Checks=')")
        assert not page.locator('#renderTarget canvas').count()
        submitted = page.evaluate('submits')
        page.wait_for_timeout(40)
        assert page.evaluate('submits') == submitted
        page.evaluate('postSample({type:"background",hidden:false});feed()')
        assert reason in page.text_content('#testNote'), page.text_content('#testNote')
    assert page.evaluate('messages.includes("stress-close")')
    assert not errors, errors
    print('GPU identity, thermal limits, stale sensors, cancellation and renderer teardown OK')
    browser.close()
