"""Offline report export regression. --local explicitly opts in to named personal examples."""
import base64, json, subprocess, sys
from pathlib import Path
from playwright.sync_api import sync_playwright
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'dist/ListeningReports-03'
CHECK = OUT / 'checks'
ART = OUT / 'posters'
ART.mkdir(parents=True,exist_ok=True)
base = 'https://reports.test/'
ui = ROOT / 'src/Listening/Reports/ui'
assets = {x.name:x for x in ui.iterdir() if x.is_file()}
assets.update({key:ROOT/'src/Listening/Panel'/key for key in ['art.js','nightfall.png']})
local = '--local' in sys.argv
errors = []

def serve(route):
    name=route.request.url.removeprefix(base)
    if name in assets:
        route.fulfill(path=assets[name])
    else:
        errors.append(name)
        route.abort()

def send(page,x):
    page.evaluate('d=>deliver(d)',x)

def load(page):
    page.route('**/*',serve)
    page.on('pageerror',lambda ex:errors.append(str(ex)))
    page.add_init_script("""(()=>{
      window.chrome??={}; window.chrome.webview={
        postMessage(s){window.last=s;document.documentElement.dataset.message=s.split('|',1)[0]}, addEventListener(t,f){window.deliver=data=>f({data})}
      }
    })()""")
    page.goto(base+'index.html')
    page.locator('html[data-message="catalog"]').wait_for(state='attached')
    send(page,dict(month=[],quarter=[],year=[]))
    assert page.locator('#empty').is_visible() and page.locator('#save').is_disabled()
    page.click('#reload')
    send(page,dict(error='模拟读取失败'))
    assert page.locator('#empty').is_visible() and page.locator('#reload').is_enabled()
    page.click('#reload')
    path = Path.home()/'AppData/Local/StillLyrics/ListeningHistory' if local else CHECK/'fixture'
    if not local:
        path.mkdir(exist_ok=True)
        rows=[]
        for month in (9,10,11,12):
            for i in range(1,25):
                title='<b id="bad">合成 & 🔆'+('超长名'*85) if i<20 else '合成单曲'+str(month)
                when=page.evaluate("([m,i])=>(BigInt(new Date(2024,m-1,i,12).getTime())*10000n+621355968000000000n).toString()",[month,i])
                fields=[when,str(i*10000)]+[base64.b64encode(x.encode()).decode() for x in (title,'艺人甲'*50)]+[f'{month:016x}{i:016x}']
                rows.append('\t'.join(fields))
        (path/'plays.tsv').write_text('\n'.join(rows)+'\n',encoding='utf8')
    batch=json.loads(subprocess.check_output([str(CHECK/'Smoke.exe'),'batch',str(path)],timeout=15,creationflags=subprocess.CREATE_NO_WINDOW))
    assert batch['catalog']['year']
    send(page,batch['catalog'])
    return batch

def png(page,kind,sheet,save=True):
    page.click('#save')
    op,names,item,payload=page.evaluate('window.last').split('|')
    assert op=='save' and item==sheet
    body=base64.b64decode(payload,validate=True)
    assert body[:8]==b'\x89PNG\r\n\x1a\n'
    if save:
        filename=ART/f'StillLyrics-{sheet.title()}-{kind}.png'
        filename.write_bytes(body)
        with Image.open(filename) as img: assert img.size==(1200,1920)
    send(page,dict(saved=True))
    return body

def film(page,key):
    page.click('#video')
    page.locator('html[data-message="video"],#save:enabled').first.wait_for(state='attached',timeout=45000)
    op,names,ext,payload=page.evaluate('window.last').split('|')
    assert op=='video' and names=='1' and ext in ('mp4','webm'),page.inner_text('#status')
    body=base64.b64decode(payload,validate=True)
    assert 1024<len(body)<=16*1024*1024
    (ART/f'StillLyrics-Motion-{key}.{ext}').write_bytes(body)
    send(page,dict(saved=True))
    print(key,ext,len(body),flush=True)

def layout(page):
    for w,h in [(620,520),(710,580),(799,620),(801,620),(1020,810),(1440,900)]:
        page.set_viewport_size(dict(width=w,height=h))
        assert page.evaluate("""()=>{
          const q=s=>document.querySelector(s),r=s=>q(s).getBoundingClientRect();
          return document.documentElement.scrollWidth<=innerWidth&&document.documentElement.scrollHeight<=innerHeight&&
            q('.analysis').scrollWidth<=q('.analysis').clientWidth+1&&r('#poster').top>=r('.pages').bottom-1&&
            r('#poster').bottom<innerHeight&&r('#save').bottom<innerHeight&&r('#choice').right<=innerWidth;
        }"""),(w,h)
    page.set_viewport_size(dict(width=1020,height=810))

def check(page,batch):
    for k in ['year','quarter','month']:
        key=batch['catalog'][k][0]
        if k!='year':page.click('[data-kind='+k+']')
        assert page.evaluate('window.last')=='report|'+key
        d=batch['reports'][key]
        send(page,d)
        assert not errors,errors
        assert page.locator('#bad').count()==0
        assert page.locator('#save').is_enabled()
        assert float(page.input_value('#seek'))==10
        layout(page)
        a=png(page,key,'story',local)
        page.click('#play')
        page.wait_for_timeout(380)
        assert float(page.input_value('#seek'))<5
        page.click('#play')
        page.focus('#seek')
        page.keyboard.press('ArrowRight')
        assert a==png(page,key,'story',False)
        page.uncheck('#names')
        page.uncheck('#dates')
        assert a!=png(page,key,'story',False)
        page.check('#dates')
        page.check('#names')
        page.select_option('#choice','0')
        assert '我选的代表曲' in page.inner_text('#story')
        if d.get('reunion'):
            page.select_option('#choice','again')
            assert '又听见' in page.inner_text('#story')
            png(page,key+'-Reunion','story',local)
        page.select_option('#choice','')
        page.click('#video')
        page.click('#cancel')
        page.locator('#save:enabled').wait_for()
        assert '取消' in page.inner_text('#status')
        if local:
            page.select_option('#choice','0')
            page.select_option('#choice','')
            page.screenshot(path=CHECK/(k+'-local.png'))
            if '--film' in sys.argv:film(page,key)
        for sheet in ['review','insights']:
            page.click('#'+sheet)
            named=png(page,key,sheet,local)
            page.uncheck('#names')
            assert named!=png(page,key,sheet,False)
            page.check('#names')
            assert not page.locator('#video').is_visible()
        page.click('#storyCard')
        print(k,'layout, privacy, scrubbing, choice, cancel, PNG OK',flush=True)
    page.click('#save')
    send(page,dict(error='模拟保存失败'))
    assert '失败' in page.inner_text('#status') and page.is_enabled('#save')
    assert not errors,errors

with sync_playwright() as pw:
    browser=pw.chromium.launch(channel='msedge',headless=True,args=['--disable-background-networking'])
    try:
        p=browser.new_page(viewport={'width':1020,'height':810},reduced_motion='reduce')
        p.set_default_timeout(7000)
        check(p,load(p))
    finally:browser.close()
