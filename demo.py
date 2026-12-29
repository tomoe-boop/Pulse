from pathlib import Path
import base64
root=Path(__file__).resolve().parent
ui=root/'ui'
text=lambda p:p.read_text('utf-8')
p=text(ui/'index.html').replace('/*STYLE*/',text(ui/'style.css')).replace('/*SCRIPT*/',text(ui/'app.js')).replace('/*DEMO*/',text(root/'demo.js')).replace('Pulse · Мониторинг компьютера','Pulse · Демонстрация')
p=p.replace('/*TUNING_SCRIPT*/',text(ui/'tuning.js')).replace('/*TUNING_FIELDS*/',text(ui/'tuning.json')).replace('/*TUNING_VALUES*/','null')
p=p.replace('/*GPU_ENGINE*/',text(ui/'gpu-engine.js')).replace('/*STRESS_SCRIPT*/',text(ui/'stress.js'))
p=p.replace('/*NATIVE_STRESS*/',text(ui/'native-stress.js')).replace('/*I18N*/',text(ui/'i18n.js'))
for asset in ['cpu.webp','gpu.webp','trio.webp','halo.webp','trioFans.webp','haloFans.webp','ram.webp','rotors.webp','fur.webp','compute.webp','scene.webp','manrope.ttf','pixel.ttf']:
 p=p.replace('@@'+asset+'@@','data:'+('font/ttf' if asset.endswith('ttf') else 'image/webp')+';base64,'+base64.b64encode((ui/asset).read_bytes()).decode())
assert '@@' not in p
output=root/'artifacts'/'Pulse-Demo.html'
output.parent.mkdir(exist_ok=True)
output.write_text(p,encoding='utf-8')
print(output)
