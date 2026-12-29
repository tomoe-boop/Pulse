"""Generate preview WebPs from one frame of each Pulse shader."""
import base64
from pathlib import Path
from shutil import which
from playwright.sync_api import sync_playwright

ui = Path(__file__).resolve().parents[1] / 'ui'
with sync_playwright() as pw:
    browser = pw.chromium.launch(executable_path=which('chromium'),
        args=['--enable-unsafe-swiftshader', '--use-angle=swiftshader'])
    page = browser.new_page()
    source = (ui / 'gpu-engine.js').read_text('utf-8')
    page.add_script_tag(content=source.replace('failIfMajorPerformanceCaveat:true', 'failIfMajorPerformanceCaveat:false'))
    for mode in ['fur', 'compute', 'scene']:
        url = page.evaluate("""async mode=>{
          const c=document.createElement('canvas');c.width=800;c.height=450;
          const engine=GpuEngine.create(c,mode);
          if(!/swiftshader/i.test(engine.renderer))throw Error('Software adapter required');
          engine.prepare();engine.submit(2.5,73,false);
          const frame=c.toDataURL('image/webp',.88);
          while(!engine.complete())await new Promise(r=>setTimeout(r,10));
          engine.dispose();return frame
        }""",mode)
        (ui / (mode+'.webp')).write_bytes(base64.b64decode(url.split(',')[1]))
    browser.close()
