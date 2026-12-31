"""Run after python demo.py with Playwright and local Chromium."""
from pathlib import Path
import json
from playwright.sync_api import sync_playwright
from shutil import which
root=Path(__file__).resolve().parent
html=(root/'artifacts'/'Pulse-Demo.html').read_text('utf-8')
with sync_playwright() as pw:
    b=pw.chromium.launch(executable_path=which('chromium'))
    p=b.new_page(viewport={'width':1280,'height':850}, accept_downloads=True, reduced_motion='no-preference')
    errors=[]
    p.on('pageerror',lambda e:errors.append(str(e)))
    p.on('console',lambda msg:errors.append(msg.text) if msg.type=='error' else None)
    p.set_content(html)
    assert p.locator('#status').inner_text()=='Деморежим'
    # WebView2 gets these sheets later, while the offline demo includes all three.
    assert p.evaluate("""async () => {
        for(const button of document.querySelectorAll('#gpuModels button')){
            const still=button.querySelector('img'), strip=new Image();
            strip.src=sheets[button.dataset.model];
            await Promise.all([still.decode(),strip.decode()]);
            if(still.naturalWidth!==990 || still.naturalHeight!==720 ||
               strip.naturalWidth!==12*660 || strip.naturalHeight!==480)return false;
        }
        return true;
    }""")
    assert 'Загрузка' not in p.inner_text('body')
    assert all(v=='Нагрузка' for v in p.locator('.load span').all_inner_texts())
    fields=json.loads((root/'ui'/'tuning.json').read_text('utf-8'))
    defaults={f['id']:f['initial'] for f in fields}
    p.click('[data-page=tuning]')
    assert p.inner_text('#title')=='Разгон'
    for k,count in [('gpu',6),('cpu',4),('ram',3)]:
        assert p.locator('#tune-'+k+' input[type=range]').count()==count
    assert p.locator('#tuning label').filter(has_text='Лимит температуры').count()==1
    assert p.locator('#tune-gpu #gpuTempLimit').count()==1
    assert 'оборудования не меняются' in p.inner_text('.profileNote')
    for f in fields:
        slider=p.locator('#'+f['id'])
        output=p.locator('#'+f['id']+'Value')
        initial=output.inner_text()
        assert f['unit'] in initial
        slider.press('ArrowRight')
        assert initial!=output.inner_text()==slider.get_attribute('aria-valuetext')
    assert p.inner_text('#gpuVoltageValue')=='0,955 В'
    assert p.inner_text('#ramClockValue')=='1625 МГц'
    assert p.inner_text('#gpuTempLimitValue')=='81 °C'
    p.click('[data-page=home]')
    p.click('[data-page=tuning]')
    assert p.inner_text('#gpuFanValue')=='51 %'
    p.click('#applyTuning')
    assert p.get_attribute('#profileState','data-kind')=='saved'
    p.click('#resetTuning')
    assert p.get_attribute('#profileState','data-kind')=='dirty'
    assert p.inner_text('#gpuFanValue')=='50 %' and p.inner_text('#ramVoltageValue')=='1,200 В'
    p.click('[data-page=home]')
    p.click('#clean')
    assert p.is_visible('#memory') and not p.is_visible('#confirmClean')
    assert 'Windows' in p.inner_text('#memoryResult')
    p.click('#cancelClean')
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
    report=export.value.path().read_text('utf-8-sig')
    assert 'Ядро 8' in report and 'Нагрузка' in report and 'Загрузка' not in report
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
    p.click('[data-page=tuning]')
    assert p.inner_text('#cpuTuningModel').startswith('<script>')
    assert p.inner_text('#cpuTuningTemp')=='—'
    assert p.is_disabled('#applyTuning') and not p.locator('#cpuVoltage').count()
    def provide(settings=None,success=True,saved=None):
        settings=settings or {}
        supported=[dict(f,current=settings.get(f['id'],f['initial']),active=f['id'] in settings,
            source='driver') for f in fields if f['id'] in ('gpuTempLimit','ramFan','gpuMemory','gpuCore')]
        supported[0].update(label='Смещение ядра',min=-150,max=250,step=5,current=0)
        p.evaluate('s=>postSample(s)',dict(type='tuning-state',controls=supported,voltageTool='AMD Ryzen Master',machine='Ryzen 5 5600 · MSI B550',saved=saved,
            reasons={'cpuVoltage':'BIOS / UEFI'},message='' if success else 'Ошибка записи',success=success))
    provide()
    assert p.locator('#tuning input[type=range]').count()==4
    assert 'BIOS / UEFI' in p.inner_text('#tune-cpu')
    assert p.input_value('#gpuCore')=='0' and p.get_attribute('#gpuCore','min')=='-150'
    p.locator('#gpuTempLimit').press('Home')
    p.locator('#ramFan').press('End')
    p.locator('#gpuCore').press('ArrowLeft')
    p.evaluate('''postSample({cpuName:'CPU',gpuName:'GeForce',gpuTemp:70,ramTemp:null,cpuTemp:55,
        ramLoad:40,gpuLoad:10,cpuLoad:15,used:6.4,total:16,uptime:7401,rows:[
        {id:'1',group:'gpu',device:'GeForce',kind:'Fan',name:'GPU Fan',value:720},
        {id:'2',group:'gpu',device:'other',kind:'Clock',name:'GPU Memory',value:1900},
        {id:'3',group:'gpu',device:'GeForce',kind:'Clock',name:'GPU Memory',value:1500}]})''')
    assert p.inner_text('#gpuFanReading')==''
    assert p.inner_text('#gpuMemoryReading')=='Сейчас 1500 МГц'
    assert p.inner_text('#cpuVoltageValue')=='—' and p.input_value('#gpuCore')=='-5'
    assert not p.locator('#gpuTempLimitReading.limitReached').count()
    assert p.evaluate('messages')==['ready']
    p.click('#applyTuning')
    assert p.is_disabled('#applyTuning') and p.is_disabled('#gpuCore')
    expected={'gpuTempLimit':60,'ramFan':100,'gpuCore':-5}
    assert p.evaluate("messages.at(-1)").startswith('tuning:')
    assert p.evaluate("JSON.parse(messages.at(-1).slice(7))")==expected
    provide(success=False)
    assert p.is_disabled('#applyTuning') and p.get_attribute('#profileState','data-kind')=='error'
    assert p.inner_text('#ramFanValue')=='40 %' and 'Ошибка записи' in p.inner_text('#profileFeedback')
    p.locator('#gpuTempLimit').press('Home')
    p.click('#applyTuning')
    provide({'gpuTempLimit':60})
    assert p.get_attribute('#profileState','data-kind')=='saved'
    assert p.locator('#gpuTempLimitReading.limitReached').count()==1
    p.click('#resetTuning')
    assert p.evaluate("messages.at(-1)")=='tuning-reset'
    provide()
    assert not p.locator('#gpuTempLimitReading.limitReached').count()
    provide(saved={'gpuTempLimit':65})
    assert 'MSI B550' in p.inner_text('#machineName') and 'перезагрузка' in p.inner_text('#restartHint')
    assert p.input_value('#gpuTempLimit')=='80' and p.is_disabled('#applyTuning')
    p.click('#loadSaved')
    assert p.input_value('#gpuTempLimit')=='65' and p.is_enabled('#applyTuning')
    assert p.is_disabled('#verifyProfile') and p.evaluate("messages.at(-1)")=='tuning-reset'
    p.click('#resetTuning')
    p.click('#verifyProfile')
    assert p.evaluate("messages.at(-1)")=='tuning-verify'
    provide()
    assert p.is_visible('#openVoltageTool') and p.is_disabled('#compareV')
    p.click('#openVoltageTool')
    assert p.evaluate("messages.at(-1)")=='voltage-tool'
    def voltage(v):
        p.evaluate("""v=>postSample({cpuName:'Ryzen 5 5600',cpuTemp:45,uptime:7402,rows:[
        {id:'vid',group:'cpu',name:'Core VID',kind:'Voltage',value:1.45},
        {id:'svi',group:'cpu',name:'Core (SVI2 TFN)',kind:'Voltage',value:v}]})""",v)
    voltage(1.2)
    assert p.inner_text('#cpuVoltageValue')=='1,200 В'
    p.click('#compareV')
    voltage(1.18)
    assert '-20 мВ' in p.inner_text('#voltageDelta')
    voltage(None)
    assert p.inner_text('#cpuVoltageValue')=='—' and 'недоступен' in p.inner_text('#voltageDelta')
    p.click('#compareV')
    p.evaluate("""postSample({type:'tuning-state',success:true,controls:[],voltageTool:'Intel XTU',reasons:{}})""")
    assert 'Intel XTU' in p.inner_text('#openVoltageTool')
    p.click('#probeVoltage')
    assert p.evaluate("messages.at(-1)")=='voltage-probe' and p.is_disabled('#probeVoltage')
    for unit,start,step,label in [('мкВ',1200000,6250,'1,19375 В'),('мВ',0,5,'-5 мВ'),('PSM',-3,1,'-4 PSM'),('1/1024 V',0,1,'-0,977 мВ')]:
        option=dict(id='cpuVoltage',label='ЦП',unit=unit,min=start-step*4,max=start,step=step,
                    current=start,active=False,source='test')
        p.evaluate('s=>postSample(s)',dict(type='tuning-state',success=True,controls=[option],reasons={}))
        voltage(1.2)
        p.locator('#cpuVoltage').press('ArrowLeft')
        assert p.inner_text('#cpuVoltageValue')==label
        assert '1,200 В' in p.inner_text('#cpuVoltageReading')
        p.click('#applyTuning')
        assert p.evaluate("JSON.parse(messages.at(-1).slice(7))")=={'cpuVoltage':start-step}

    p.evaluate("""postSample({type:'tuning-state',success:true,controls:[],voltageTool:'',reasons:{cpuVoltage:'Процессор не поддерживает'}})""")
    assert not p.locator('#openVoltageTool').count() and 'Процессор не поддерживает' in p.inner_text('#tune-cpu')
    p.evaluate("""postSample({nvidia:true,gpuName:'NVIDIA GeForce',gpuCoreVoltage:.891,
        gpuTemp:47,nvThermal:{target:80,gpuMaxMargin:-3,driver:'580'},rows:[],uptime:7402})""")
    assert not p.locator('#gpuVoltage,#gpuTempLimit').count()
    assert p.inner_text('#gpuVoltageValue')=='0,891 В'
    assert p.inner_text('#gpuTempLimitValue')=='80 °C'
    assert 'T.Limit -3 °C' in p.inner_text('#gpuTempLimitReading')
    p.evaluate("postSample({nvidia:true,gpuTemp:50,rows:[],uptime:7402})")
    assert p.inner_text('#gpuTempLimitValue')=='—' and p.inner_text('#gpuVoltageValue')=='—'
    assert not p.inner_text('#gpuTempLimitReading')
    print('Tuning: capability discovery, draft, selective apply, failure and reset OK')
    p.click('[data-page=home]')
    p.evaluate("postSample({adapter:'Ethernet',up:.012,down:1620,uptime:7402,rows:[]})")
    assert p.inner_text('#networkAdapter')=='Ethernet'
    assert '1,62 Гбит/с' in p.inner_text('#network') and '12,0 Кбит/с' in p.inner_text('#network')
    assert '202,500 МБ/с' in p.get_attribute('#network b','title')
    provide(success=False)
    assert p.is_visible('#toast') and 'Ошибка записи' in p.inner_text('#toast')
    p.evaluate("postSample({cpuClock:4200,cpuPeak:4600,cpuEffective:3100,rows:[],uptime:7401})")
    assert 'Средняя частота' in p.inner_text('#cpu') and 'эффективная' in p.get_attribute('#cpu .stats > :first-child','title')
    p.evaluate("postSample({cpuClock:3200,estimatedClock:true,rows:[],uptime:7401})")
    assert 'Оценка ОС' in p.inner_text('#cpu')
    p.evaluate("postSample({error:'Ошибка чтения датчиков'})")
    assert p.is_disabled('#export') and 'ГГц' not in p.inner_text('#cpu .stats')
    p.evaluate('''postSample({cpuName:'CPU',gpuName:'GeForce',gpuTemp:50,ramTemp:null,cpuTemp:null,
        ramLoad:40,gpuLoad:0,cpuLoad:10,used:6.4,total:16,uptime:7402,
        rows:[{id:'one',group:'cpu',name:'CPU Package',kind:'Temperature',value:null,device:'=example'}]})''')
    p.click('#ram .absent')
    assert p.is_visible('#system')
    p.click('#export')
    assert p.evaluate('messages.at(-1)').startswith('csv:"Pulse')
    assert "'=example" in p.evaluate('messages.at(-1)')
    p.click('#pause');p.click('#pause');p.click('#settings');p.select_option('#rate','5000')
    assert not p.is_visible('#uninstall')
    assert p.evaluate('messages.slice(-3,-1)')==['pause','resume']
    assert not p.is_checked('#pixelFont')
    p.click('[data-choice="pixel"]')
    assert p.is_checked('#pixelFont')
    p.click('#pixelFont')
    assert p.get_attribute('html','data-pixel-font')=='off'
    p.click('[data-choice="graphite"]')
    p.click('#pixelFont')
    for model in ['trio','gpu','halo']:
        p.click(f'[data-model="{model}"]')
        assert p.locator('#gpuModels [aria-pressed=true]').count()==1
        assert p.evaluate("""() => [...document.querySelectorAll('.gpuArt .duoLights')].every(g =>
            (getComputedStyle(g).display !== 'none') === (document.documentElement.dataset.gpuModel === 'gpu'))""")
        assert p.is_visible('[data-model="gpu"] .duoLights')
        assert p.locator('[data-model="halo"] .haloLights circle').count()==2
        assert p.evaluate('''model => [...document.querySelectorAll('.gpuArt .haloLights')].every(g =>
            (getComputedStyle(g).display !== 'none') === (model === 'halo'))''',model)
        assert p.evaluate("id=>Array.from(document.querySelectorAll('.gpuArt .still')).every(el=>el.getAttribute('href')===document.querySelector('[data-model='+id+'] img').src)",model)
    assert not p.is_checked('#oled')
    p.click('#oled')
    for theme in ['light','ocean','graphite','ice','pine','rose','amber','sunset','aurora','pixel','plum']:
        p.click(f'[data-choice="{theme}"]')
        assert p.get_attribute('html','data-theme')==theme
        assert p.evaluate("""() => [...document.querySelectorAll('.duoLights path,.trioLights path,.haloLights circle,.haloLights path')].every(path =>
            getComputedStyle(path).stroke === getComputedStyle(document.querySelector('.brand svg')).color)""")
        assert p.locator('[data-choice][aria-pressed=true]').count()==1
    p.wait_for_timeout(350)
    assert p.evaluate("['body','header','#cpu','#prefs'].every(s=>getComputedStyle(document.querySelector(s)).backgroundColor==='rgb(0, 0, 0)')")
    p.click('#oled')
    assert p.get_attribute('html','data-oled')=='off' and p.get_attribute('html','data-theme')=='plum'
    p.click('#oled')
    assert not p.is_checked('#snow')
    p.click('#snow')
    assert p.locator('#snowfall span').count()==36
    p.evaluate("postSample({type:'background',hidden:true})")
    assert not p.is_visible('#snowfall')
    p.evaluate("postSample({type:'background',hidden:false})")
    assert p.is_visible('#snowfall')
    p.click('#snow')
    assert not p.locator('#snowfall span').count()
    p.click('#snow')
    p.click('#motion')
    assert not p.locator('#snowfall span').count() and p.is_disabled('#snow')
    assert p.get_attribute('html','data-motion')=='off'
    prefs=p.evaluate('JSON.parse(messages.at(-1).slice(6))')
    assert prefs=={'theme':'plum','language':'ru','checkUpdates':False,'pixelFont':True,'gpuModel':'halo','motion':False,'snow':True,'oled':True,'rate':5000,'unit':'C'}
    p.evaluate("postSample({type:'preferences-error',message:'Ошибка сохранения'})")
    assert p.inner_text('#prefMessage')=='Ошибка сохранения'
    p.keyboard.press('Escape')
    p.click('[data-page="home"]')
    p.click('#clean')
    assert '6,4 из 16,0 ГБ' in p.inner_text('#memoryUsage')
    p.click('#cancelClean')
    assert 'clean-memory' not in p.evaluate('messages')
    p.click('#pause')
    p.click('#clean')
    p.click('#confirmClean')
    assert p.locator('#confirmClean').is_disabled()
    assert p.evaluate("messages.filter(x=>x==='clean-memory-expanded').length")==1
    p.evaluate("postSample({type:'memory-clean',success:true,message:'Доступно 900 → 950 МБ'})")
    assert '950 МБ' in p.inner_text('#memoryResult')
    assert p.inner_text('#status')=='Пауза'
    p.click('#cancelClean')
    p.click('#pause')
    p.click('#clean')
    p.uncheck('#expandedClean')
    p.click('#confirmClean')
    assert p.evaluate('messages.at(-1)')=='clean-memory'
    p.keyboard.press('Escape')
    p.evaluate("postSample({type:'memory-clean',success:false,message:'Не удалось очистить ОЗУ'})")
    assert p.is_visible('#toast') and 'Не удалось' in p.inner_text('#toast')
    assert p.locator('#clean').is_enabled()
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
    restored=native.replace('<body>', '<body data-installed>').replace('/*PREFS*/',
        'window.pulseSettings={theme:"ocean",pixelFont:true,gpuModel:"trio",rate:2000,unit:"F",motion:true,snow:true,oled:true};')
    restored=restored.replace('window.tuningValues=null','window.tuningValues='+json.dumps(expected))
    p.set_content(restored)
    assert p.is_checked('#pixelFont') and p.get_attribute('[data-model="trio"]','aria-pressed')=='true'
    assert p.is_checked('#oled') and p.get_attribute('html','data-theme')=='ocean'
    assert p.input_value('#rate')=='2000' and p.get_attribute('[data-unit="F"]','class')=='active'
    assert p.locator('#snowfall span').count()==36
    p.emulate_media(reduced_motion='reduce')
    p.wait_for_selector('html[data-motion=off]',state='attached')
    assert p.is_disabled('#motion') and not p.locator('#snowfall span').count()
    p.set_viewport_size({'width':500,'height':460})
    assert p.evaluate('document.body.scrollWidth <= innerWidth')
    p.click('[data-page=tuning]')
    assert p.inner_text('#gpuTempLimitValue')=='—' and p.inner_text('#cpuVoltageValue')=='—'
    provide()
    assert p.inner_text('#gpuTempLimitValue')=='80 °C' and p.is_disabled('#applyTuning')
    assert p.evaluate('document.body.scrollWidth <= innerWidth')
    assert p.is_visible('#applyTuning') and p.is_visible('#resetTuning')
    p.click('#settings')
    assert p.is_visible('#uninstall') and 'Удалить Pulse с ПК' in p.inner_text('#uninstall')
    p.keyboard.press('Escape')
    assert p.evaluate('messages')==['ready']
    p.click('#settings')
    p.click('#uninstall')
    assert p.evaluate('messages')==['ready','uninstall']
    assert not errors,errors
    print('WebView2 simulation: sensors, export, theme persistence, motion, RAM confirmation, results and removal OK')
    b.close()
