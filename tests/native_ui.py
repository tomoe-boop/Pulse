"""End-to-end WebView client with explicitly supplied sensor and worker messages."""
from pathlib import Path
from shutil import which
from playwright.sync_api import sync_playwright
import json

root = Path(__file__).resolve().parents[1]
html = (root/'artifacts/Pulse-Demo.html').read_text('utf-8')
stub = """window.messages=[];window.chrome??={};window.chrome.webview={
 addEventListener:(k,cb)=>window.postSample=d=>cb({data:d}),
 postMessage:s=>window.messages.push(s)};"""
native = html.replace((root/'demo.js').read_text('utf-8'),stub)
with sync_playwright() as pw:
    browser=pw.chromium.launch(executable_path=which('chromium'))
    p=browser.new_page(viewport={'width':1180,'height':750})
    errors=[]
    p.on('pageerror',lambda e: errors.append(str(e)))
    p.set_content(native)
    p.click('[data-page=stress]')
    p.click('[data-target=cpu]')
    assert p.is_disabled('#nativeStart')
    p.evaluate("""postSample({type:'load-limits',threads:8,free:6000,backend:'AVX2 + FMA'});
        window.feed=cpuTemp=>postSample({cpuName:'Ryzen',ramName:'DDR4',cpuLoad:38,ramLoad:20,
          cpuTemp,ramTemp:42,total:16,used:10,rows:[],uptime:120});feed(90)""")
    assert p.is_disabled('#nativeStart')
    p.evaluate('feed(45)')
    assert p.is_enabled('#nativeStart')
    p.click('[data-cpu=mixed]')
    p.locator('#loadThreads').press('ArrowLeft')
    p.select_option('#loadDuration','30')
    p.click('#nativeStart')
    p.click('#loadCancel')
    assert not p.evaluate("messages.some(m=>m.startsWith('load-start:'))")

    def start():
        p.click('#nativeStart')
        p.click('#loadGo')
        assert p.is_disabled('[data-target=gpu]')
        return json.loads(p.evaluate("messages.filter(m=>m.startsWith('load-start:')).at(-1).slice(11)"))
    def state(final=False):
        p.evaluate("""final=>postSample({type:'load-state',status:final?'stopped':'running',mode:'mixed',final,
          elapsed:6.5,progress:.25,cycle:3,pattern:'mixed',speed:2.5,errors:3,last:'worker=2'})""",final)
    assert start()==dict(mode='mixed',threads=7,seconds=30,amount=1,percent=True,cycles=1)
    state()
    assert p.inner_text('#loadElapsed')=='00:06' and p.inner_text('#loadCycle')=='3'
    assert p.inner_text('#loadSpeed')=='2,50 GFLOPS' and p.inner_text('#loadErrors')=='3'
    assert p.is_visible('#loadErrors.hasErrors') and p.evaluate("messages.at(-1)==='load-alive'")
    p.keyboard.press('Escape')
    assert p.evaluate("messages.at(-1)==='load-stop'")
    state(True)
    p.click('#nativeLog')
    assert p.evaluate("messages.at(-1)==='load-log'")
    p.click('[data-target=ram]')
    assert p.input_value('#loadAmount')=='80'
    p.evaluate("""window.memory=used=>postSample({cpuName:'Ryzen',ramName:'DDR4',
      cpuTemp:45,ramTemp:34,total:16,used,rows:[],uptime:120});memory(12)""")
    p.click('#nativeStart')
    assert '3276' in p.inner_text('#loadSummary')
    p.evaluate('memory(6)')
    p.click('#loadGo')
    assert json.loads(p.evaluate("messages.at(-1).slice(11)"))==dict(
        mode='ram',threads=7,seconds=1800,amount=3276,percent=False,cycles=1)
    p.evaluate("""postSample({type:'load-state',status:'stopped',mode:'ram',final:true,
        errors:3,last:'worker=2',elapsed:20})""")
    for tab in ['ram','cpu','gpu','ram']:
        p.click(f'[data-target={tab}]')
        assert p.is_visible('#nativeLog')==(tab=='ram')
    assert p.inner_text('#loadErrors')=='3' and p.inner_text('#loadErrorDetail')=='worker=2'
    p.click('#nativeLog')
    assert p.evaluate("messages.at(-1)==='load-log'")
    count=p.evaluate("messages.filter(m=>m.startsWith('load-start:')).length")
    p.click('#nativeStart')
    p.evaluate('memory(12)')
    p.click('#loadGo')
    assert p.evaluate("messages.filter(m=>m.startsWith('load-start:')).length")==count
    assert p.is_visible('#nativeLog')
    p.select_option('#loadUnit','mb')
    p.fill('#loadAmount','99999')
    assert p.is_disabled('#nativeStart')
    p.fill('#loadAmount','128')
    p.fill('#loadCycles','2')
    assert start()==dict(mode='ram',threads=7,seconds=1800,amount=128,percent=False,cycles=2)
    p.evaluate("postSample({type:'background',hidden:true})")
    assert p.evaluate("messages.at(-1)==='load-stop'")
    state(True)
    p.evaluate("postSample({type:'background',hidden:false})")
    start()
    p.click('[data-page=system]')
    assert p.evaluate("messages.slice(-2).join(',')==='load-stop,stress-close'")
    state(True)
    p.click('#settings')
    p.click('#pixelFont')
    p.select_option('#language','en')
    assert p.inner_text('#prefsTitle')=='Settings'
    assert not p.is_checked('#checkUpdates')
    p.click('#checkNow')
    assert p.evaluate("messages.at(-1)==='check-update'")
    p.click('#checkUpdates')
    assert p.evaluate("JSON.parse(messages.at(-1).slice(6)).checkUpdates")
    p.click('#checkUpdates')
    assert p.get_attribute('html','lang')=='en'
    # Hardware messages are supplied by C# after the page is already in English.
    p.evaluate('''() => {
        const sample=document.createElement("span");
        sample.id="testSensorMessage";
        sample.textContent="Датчики оборудования · Кулер ЦП · Сохранённый профиль";
        sample.title="XTU заблокировал изменение напряжения. Pulse не отключает защиту процессора.";
        document.body.append(sample);
    }''')
    assert p.inner_text('#testSensorMessage')=='Hardware sensors · CPU fan · Saved profile'
    assert p.get_attribute('#testSensorMessage','title').startswith('XTU blocked the voltage change.')
    p.evaluate('document.querySelector("#testSensorMessage").textContent="Максимум ядра · 3500 МГц"')
    assert p.inner_text('#testSensorMessage')=='Maximum core clock · 3500 MHz'
    prefs=p.evaluate("JSON.parse(messages.at(-1).slice(6))")
    assert 'glass' not in prefs and prefs['pixelFont'] and prefs['language']=='en'
    for choice in p.locator('[data-choice]').all():
        choice.click()
        assert p.evaluate("""getComputedStyle(document.querySelector('.trioLights path')).stroke===
            getComputedStyle(document.querySelector('.brand svg')).color""")
    p.click('#close')
    p.click('[data-page=stress]')
    assert p.inner_text('#loadTitle')=='RAM stress test'
    assert p.evaluate("getComputedStyle(document.querySelector('#loadTitle')).fontFamily.includes('PulsePixel')")
    for width in [1280,950,720,500,360]:
        p.set_viewport_size(dict(width=width,height=600))
        assert p.evaluate("document.body.scrollWidth <= innerWidth"),width
    p.click('#settings')
    p.select_option('#language','ru')
    assert p.inner_text('#prefsTitle')=='Настройки'
    assert p.inner_text('#testSensorMessage')=='Максимум ядра · 3500 МГц'
    assert p.get_attribute('#testSensorMessage','title').startswith('XTU заблокировал изменение')
    assert not errors,errors
    browser.close()
    print('CPU/RAM commands, safeguards, language, pixel font, Trio lighting OK')
