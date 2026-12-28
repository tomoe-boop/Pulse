"""Run after python demo.py with Playwright and local Chromium."""
from pathlib import Path
from playwright.sync_api import sync_playwright
from shutil import which
root=Path(__file__).resolve().parent
html=(root/'artifacts'/'Pulse-Demo.html').read_text('utf-8')
with sync_playwright() as pw:
    b=pw.chromium.launch(executable_path=which('chromium'))
    p=b.new_page(viewport={'width':1280,'height':850}, accept_downloads=True)
    errors=[]
    p.on('pageerror',lambda e:errors.append(str(e)))
    p.on('console',lambda msg:errors.append(msg.text) if msg.type=='error' else None)
    p.set_content(html)
    assert p.locator('#status').inner_text()=='Деморежим'
    p.click('#pause')
    old=p.inner_text('#up')
    p.wait_for_timeout(1100)
    assert p.inner_text('#up')==old
    p.click('[data-metric="Temp"]')
    p.select_option('#range','900')
    assert '15 мин' in p.text_content('#chart')
    p.click('[data-line="gpu"]')
    assert p.locator('#chart circle').count()==2
    p.locator('#plot').hover()
    assert p.locator('#tip').is_visible()
    p.click('#settings')
    assert not p.is_visible('#uninstall')
    p.click('[data-unit="F"]')
    p.select_option('#rate','2000')
    p.keyboard.press('Escape')
    assert '°F' in p.inner_text('#cpu')
    p.click('[data-detail="cpu"]')
    assert p.input_value('#group')=='cpu'
    p.fill('#query','ядро')
    assert p.locator('#readings tr').count()==8
    p.click('#reset')
    assert p.locator('#readings tr:first-child td:nth-child(2)').inner_text()==p.locator('#readings tr:first-child td:nth-child(3)').inner_text()
    p.click('[data-page="system"]')
    assert 'PawnIO' in p.inner_text('#info')
    p.click('[data-page="home"]')
    with p.expect_download(timeout=4000) as export:
        p.click('#export')
    assert 'Ядро 8' in export.value.path().read_text('utf-8-sig')
    p.click('#pause')
    assert p.inner_text('#status')=='Деморежим'
    print('Demo: chart, pause, units, search, min/max, hardware, CSV OK')
    native=html.replace((root/'demo.js').read_text('utf-8'),'''
      window.messages=[];
      window.chrome ??= {}; window.chrome.webview={addEventListener:(k,cb)=>window.postSample=d=>cb({data:d}),postMessage:s=>window.messages.push(s)};
    ''')
    p.goto('about:blank')
    p.set_content(native)
    assert p.evaluate("window.messages")==['ready']
    assert p.locator('#export').is_disabled()
    p.evaluate("""postSample({cpuName:'<script>unsafe</'+'script>',gpuName:'GeForce',ramName:'16 ГБ',
      cpuLoad:10,ramLoad:40,gpuLoad:0,gpuTemp:50,ramTemp:null,cpuTemp:null,used:6.4,total:16,
      uptime:7400,rows:[{id:'one',group:'cpu',name:'CPU Package',kind:'Temperature',value:null,device:'=example'}]})""")
    assert p.inner_text('#cpu .model').startswith('<script>')
    assert 'Нет данных' in p.inner_text('#ram')
    assert '0 %' in p.inner_text('#gpu')
    assert '50' in p.inner_text('#gpu .temp')
    assert p.inner_text('#up')=='02:03:20'
    p.click('#ram .absent')
    assert p.is_visible('#system')
    p.click('#export')
    assert p.evaluate('messages.at(-1)').startswith('csv:"Pulse')
    assert "'=example" in p.evaluate('messages.at(-1)')
    p.click('#pause');p.click('#pause');p.click('#settings');p.select_option('#rate','5000')
    assert not p.is_visible('#uninstall')
    assert p.evaluate('messages.slice(-3)')==['pause','resume','5000']
    p.keyboard.press('Escape')
    p.click('[data-page="home"]')
    p.evaluate("""window.testData={
      cpuName:'AMD Ryzen',gpuName:'GeForce',ramName:'DDR5',cpuLoad:26,gpuTemp:50,ramTemp:null,cpuTemp:null,
      used:6.4,total:16,uptime:7400,rows:[],driver:{state:'missing',description:'Не найден'},
      help:{title:'Нет температуры ЦП и ОЗУ',hint:'Установите официальную подписанную версию PawnIO и перезапустите Pulse. Драйвер нужен для прямого доступа к датчикам.',download:true,elevate:true}
    };postSample(testData)""")
    assert p.is_visible('#access') and 'Не найден' in p.inner_text('#accessTitle')
    p.click('#getDriver')
    p.click('#restart')
    assert p.evaluate("messages.slice(-2)")==['pawnio','elevate']
    p.evaluate("""testData.driver={state:'denied',description:'Нет доступа'};
      testData.help.download=false;postSample(testData)""")
    assert not p.is_visible('#getDriver') and 'Нет доступа' in p.inner_text('#accessTitle')
    p.evaluate("""testData.driver={state:'ready',description:'Доступен'};
      testData.help.elevate=false;testData.cpuTemp=54;testData.info={'Датчик ЦП':'Intel · CPU Package'};postSample(testData)""")
    assert p.get_attribute('#cpu .temp','title')=='Intel · CPU Package'
    assert '54' in p.inner_text('#cpu') and 'Нет данных' in p.inner_text('#ram')
    p.click('#restart')
    assert p.evaluate("messages.at(-1)")=='restart'
    p.evaluate("testData.ramTemp=36;postSample(testData)")
    assert not p.is_visible('#access') and '36' in p.inner_text('#ram')
    p.evaluate("postSample({error:'Ошибка чтения'})")
    assert p.inner_text('#notice')=='Ошибка чтения'
    p.goto('about:blank')
    p.set_content(native.replace('<body>', '<body data-installed>'))
    p.click('#settings')
    assert p.is_visible('#uninstall') and 'Удалить Pulse с ПК' in p.inner_text('#uninstall')
    p.keyboard.press('Escape')
    assert p.evaluate('messages')==['ready']
    p.click('#settings')
    p.click('#uninstall')
    assert p.evaluate('messages')==['ready','uninstall']
    assert not errors,errors
    print('Simulated WebView2 bridge: messaging, missing sensors, escaping, export, settings, errors OK')
    b.close()
