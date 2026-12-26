'use strict';
const $ = id => document.getElementById(id);
const buttons = [...document.querySelectorAll('[data-kind]')];
const main = document.querySelector('main');
const bridge = window.chrome?.webview;
const {fmt, duration} = art;
const types = {month:'月报',quarter:'季报',year:'年报'};
const periodName = key => key.slice(0,4)+' 年'+(key.length===4?'':key[5]==='Q'?' 第'+'一二三四'[Number(key[6])-1]+'季度':' '+Number(key.slice(5))+' 月');
const monthDay = iso => Number(iso.slice(5,7))+'月'+Number(iso.slice(8))+'日';
const active = d => d.months.filter(m=>m.ms>0);
let catalog, data, kind='year', pending='', ready=false, sheet='story';
const previous = {};
const sheets={story:'storyCard',review:'review',insights:'insights'};
const reduced=matchMedia('(prefers-reduced-motion: reduce)');
const lengthSec=storyMotion.seconds;
let drawFrame,animation,controller;
function showFrame(t){
  drawFrame($('poster').getContext('2d'),t);
  $('seek').value=t;
  $('clock').value='0:'+String(Math.floor(t)).padStart(2,'0');
}
function stop(){
  cancelAnimationFrame(animation);animation=0;
  $('play').textContent=Number($('seek').value)>=lengthSec?'重播':'播放';
  $('play').setAttribute('aria-label',$('play').textContent+'音乐故事');
}
function start(offset){
  stop();
  const origin=performance.now()-offset*1000;
  $('play').textContent='暂停';
  $('play').setAttribute('aria-label','暂停音乐故事');
  let last=-100;
  function tick(now){
    const t=Math.min(lengthSec,(now-origin)/1000);
    if(now-last>=32||t===lengthSec){showFrame(t);last=now}
    if(t===lengthSec)stop();
    else animation=requestAnimationFrame(tick);
  }
  tick(performance.now());
}
function finish(){
  if(drawFrame)showFrame(lengthSec);
  stop();
}
$('play').onclick=()=>{
  const t=Number($('seek').value);
  if(animation)stop();else start(t>=lengthSec?0:t);
};
$('seek').oninput=()=>{stop();showFrame(Number($('seek').value))};
reduced.onchange=()=>{if(reduced.matches)finish()};
document.addEventListener('visibilitychange',()=>{if(document.hidden&&animation)finish()});
async function video(){
  if(!drawFrame||pending)return;
  finish();
  controller=new AbortController();
  pending='encoding';controls();
  try{
    let progress=-1;
    const clip=await motionFile.encode(drawFrame,lengthSec,f=>{
      const next=Math.floor(f*100);
      if(next!==progress){
        $('status').textContent='生成短片 '+next+'% · 请保持窗口可见';
        progress=next;
      }
    },controller.signal);
    if(controller.signal.aborted)throw new DOMException('已取消','AbortError');
    pending='video';controls();
    $('status').textContent='正在保存 '+clip.ext.toUpperCase()+'…';
    bridge.postMessage('video|'+Number($('names').checked)+'|'+clip.ext+'|'+clip.base64);
  }catch(e){
    error(e.name==='AbortError'?'已取消生成':(e.message||'视频生成失败，请重试。'));
  }finally{controller=null}
}

function element(tag,text){
  const el=document.createElement(tag);
  if(text!==undefined)el.textContent=text;
  return el;
}
function controls(){
  $('reload').disabled=!!pending;
  for(const b of buttons){
    b.disabled=!!pending||!catalog?.[b.dataset.kind]?.length;
    b.setAttribute('aria-pressed',String(kind===b.dataset.kind));
  }
  $('period').disabled=!!pending||!catalog?.year.length;
  $('names').disabled=$('save').disabled=!!pending||!ready;
  const inStory=sheet==='story';
  $('pick').hidden=$('playback').hidden=$('datesLabel').hidden=!inStory;
  $('video').hidden=!inStory||pending==='encoding';
  $('cancel').hidden=pending!=='encoding';
  for(const id of ['play','seek','choice','video','dates'])$(id).disabled=!!pending||!ready||!inStory;
  $('video').disabled||=!motionFile.available();
  for(const [name,id] of Object.entries(sheets)){
    $(id).disabled=!!pending||!ready;
    $(id).setAttribute('aria-pressed',String(name===sheet));
  }
}
function error(text){
  if(['save','encoding','video'].includes(pending)&&ready) $('status').textContent=text;
  else{
    ready=false;
    main.hidden=true;
    $('empty').hidden=false;
    $('empty').textContent=text;
  }
  pending='';
  controls();
}
function ask(action){
  finish();
  pending=action;
  controls();
  try{
    if(action==='save'){
      $('status').textContent='正在保存…';
      const bytes=$('poster').toDataURL('image/png').split(',')[1];
      bridge.postMessage('save|'+Number($('names').checked)+'|'+sheet+'|'+bytes);
    }else bridge.postMessage(action);
  }catch{
    error(action==='save'?'保存失败，请重试。':'无法连接本机记录，请重新打开报告。');
  }
}
function openReport(next,key){
  kind=next;
  const keys=catalog[kind];
  $('period').replaceChildren(...keys.map(k=>new Option(periodName(k),k)));
  $('period').value=keys.includes(key)?key:keys[0];
  previous[kind]=$('period').value;
  ready=false;
  ask('report|'+previous[kind]);
}

function breakdown(d){
  const monthly=d.kind!=='month';
  const box=$('breakdown'), head=box.querySelector('thead tr');
  box.querySelector('summary').textContent=monthly?'每月听歌时长和艺人变化':'一周里，哪天听得更久？';
  head.replaceChildren(...(monthly?['月份','听歌日均','听得最久的艺人']:['星期','有记录的天数','听歌日均']).map(t=>element('th',t)));
  const avg=(ms,n)=>n?duration(Math.round(ms/n)):'—';
  let rows;
  if(monthly){
    rows=d.months.map(m=>[m.month+' 月',avg(m.ms,m.days),m.days?(m.artistTies>1?'并列 · ':'')+m.topArtist:'无记录']);
  }else{
    const offset=(new Date(d.start+'T00:00:00Z').getUTCDay()+6)%7;
    rows=[...'一二三四五六日'].map((day,i)=>{
      const values=d.daily.filter((ms,k)=>ms&&(k+offset)%7===i);
      return ['周'+day,values.length?values.length+' 天':'无记录',avg(values.reduce((a,b)=>a+b,0),values.length)];
    });
  }
  box.querySelector('tbody').replaceChildren(...rows.map(values=>{
    const tr=element('tr');
    values.forEach(t=>{const cell=element('td',t);cell.title=t;tr.append(cell)});
    return tr;
  }));
  $('basis').textContent='听歌日均只按有播放记录的天数计算。统计截至 '+d.end.replaceAll('-','.')+'，缺少记录的日期不参与平均。';
}
function describe(d){
  $('summary').textContent=periodName(d.key)+' · 听歌'+types[d.kind];
  $('coverage').textContent=musicStory.coverage(d);
  const ms=active(d);
  const rows=[];
  if(kind==='month'){
    const best=Math.max(...d.daily), day=d.daily.indexOf(best)+1;
    rows.push(day+' 日'+(d.daily.filter(x=>x===best).length>1?'并列':'')+'听得最久，共 '+duration(best)+'。'+
      (d.repeatSongs?'有 '+fmt(d.repeatSongs)+' 首歌在不同日期听过，占本月曲目的 '+(100*d.repeatSongs/d.songCount).toFixed(1)+'%。':''));
  }else if(ms.length>=2){
    const all=kind==='quarter'&&ms.length===3?'这个季度的三个月':'有记录的 '+ms.length+' 个月';
    rows.push(all+'里，'+(d.sharedSongs?'有 '+fmt(d.sharedSongs)+' 首歌每月都听过':'没有每月都出现的歌曲')+
      (d.sharedArtists?'，还有 '+fmt(d.sharedArtists)+' 位艺人月月在听。':'。'));
    if(kind==='quarter'){
      const best=ms.reduce((a,b)=>a.ms*b.days>=b.ms*a.days?a:b);
      const tied=ms.some(m=>m!==best&&m.ms*best.days===m.days*best.ms);
      rows.push('只算有记录的日子，'+best.month+' 月日均听歌时间'+(tied?'并列':'')+'最长，平均 '+duration(Math.round(best.ms/best.days))+'。');
    }else{
      const best=ms.reduce((a,b)=>a.ms>=b.ms?a:b);
      rows.push(best.month+' 月占全年已记录时长的 '+(100*best.ms/d.totalMs).toFixed(1)+'%。');
    }
  }else rows.push('目前只有 '+ms[0].month+' 月有记录。这个月共播放 '+fmt(d.playCount)+' 次。');
  if(d.streak.days>1) rows.push(monthDay(d.streak.start)+'到 '+monthDay(d.streak.end)+'，连续 '+d.streak.days+' 天有音乐。');
  const high=Math.max(...d.hours), h=d.hours.indexOf(high);
  const time=String(h).padStart(2,'0')+':00–'+String(h+1).padStart(2,'0')+':00';
  rows.push(time+' 听得'+(d.hours.filter(x=>x===high).length>1?'并列':'')+'最久，累计 '+duration(high)+'。');
  const analysis=sheet==='insights';
  let body=analysis?insights.story(d):rows;
  if(sheet==='story'){
    const s=musicStory.make(d,$('choice').value);
    body=[musicStory.name(s.track),s.tag+'，'+fmt(s.track.count)+' 次，分布在 '+s.track.days+' 天。'];
    if($('choice').value!=='again')body.push(s.detail);
    if(d.kind==='quarter'&&ms.length>1)body.push(rows[0]);
  }
  $('story').replaceChildren(...body.map(s=>element('p',s)));
  if(sheet!=='review')$('story').firstChild.className='lead';
  $('discoveries').hidden=sheet==='review';
  if(sheet!=='review')musicStory.findings(d,$('discoveries'),element);
  $('comparison').hidden=!analysis;
  if(analysis)insights.compare($('comparison'),d,element);
  const leaders=[
    ['播放最多的歌',d.topPlays,fmt(d.topPlays.count)+' 次'],
    ['听得最久的歌',d.topTime,duration(d.topTime.ms)],
    ['听过天数最多的歌',d.topDays,fmt(d.topDays.days)+' 天'],
    ['听得最久的艺人',d.topArtist,duration(d.topArtist.ms)]
  ];
  $('leaders').replaceChildren(...leaders.map(([label,top,value])=>{
    const line=element('div'),dt=element('dt',label+(top.ties>1?'（'+top.ties+(top.title?' 首':' 位')+'并列）':''));
    dt.append(element('span',value));
    line.append(dt);
    const listed=top.leaders||[top];
    for(const rank of listed){
      const dd=element('dd',rank.title||rank.artist);
      if(rank.title)dd.append(element('small',rank.artist));
      line.append(dd);
    }
    if(listed.length<top.ties)line.append(element('dd','另有 '+fmt(top.ties-listed.length)+' 项并列'));
    return line;
  }));
  breakdown(d);
  document.querySelector('.analysis').scrollTop=0;
}
function render(animate=false){
  try{
    stop();
    const names=$('names').checked;
    drawFrame=null;
    if(sheet==='story'){
      drawFrame=storyMotion.create(data,names,musicStory.make(data,$('choice').value),$('dates').checked);
      if(animate&&!reduced.matches&&!document.hidden)start(0);
      else finish();
    }else poster.draw($('poster'),data,names,sheet);
    $('save').lastChild.textContent={story:'保存故事图',review:'保存回顾图',insights:'保存分析图'}[sheet];
    $('poster').setAttribute('aria-label',periodName(data.key)+'分享图，'+data.days+' 天，'+duration(data.totalMs)+(names?'，含歌曲及艺人名称':'，已隐藏名称'));
    $('status').textContent=sheet==='story'&&!motionFile.available()?'当前运行时仅支持图片导出':
      'PNG · 1200 × 1920'+(sheet==='story'?'　/　10 秒无声短片':'')+(names?'':' · 隐藏名称');
    $('empty').hidden=true;
    main.hidden=false;
    ready=true;pending='';
    controls();
  }catch{error('分享图未能生成，请刷新重试。')}
}
function receive({data:d}){
  if(d.error){error(d.error);return}
  if(pending==='catalog'){
    catalog=d;
    if(!catalog.year.length){error('本机还没有听歌记录。请在听歌统计里开始记录或导入历史，再点右上角刷新。');return}
    openReport(kind,previous[kind]);
  }else if(pending==='report|'+d.key){
    data=d;
    const options=[new Option('自动 · '+musicStory.make(d,'').track.title,'')];
    if(d.reunion)options.push(new Option('又听见 · '+musicStory.name(d.reunion),'again'));
    d.choices.forEach((s,i)=>options.push(new Option('自选 · '+s.title+' — '+s.artist,String(i))));
    $('choice').replaceChildren(...options);
    describe(d);
    render(true);
  }else if(pending==='save'||pending==='video'){
    $('status').textContent=d.saved?(pending==='video'?'短片':'分享图')+'已保存到本机':'已取消保存';
    pending='';controls();
  }
}
for(const b of buttons)b.onclick=()=>{if(b.dataset.kind!==kind)openReport(b.dataset.kind,previous[b.dataset.kind])};
$('period').onchange=()=>openReport(kind,$('period').value);
$('names').onchange=$('dates').onchange=()=>render();
$('choice').onchange=()=>{describe(data);render(true)};
for(const [name,id] of Object.entries(sheets))$(id).onclick=()=>{
  if(sheet!==name){sheet=name;describe(data);render(true)}
};
$('cancel').onclick=()=>controller?.abort();
$('video').onclick=video;
$('save').onclick=()=>ask('save');
$('reload').onclick=()=>ask('catalog');
if(bridge){
  bridge.addEventListener('message',receive);
  $('reload').disabled=true;
  art.pic.decode().then(()=>ask('catalog')).catch(()=>error('封面插画未能加载，请重新打开报告。'));
}else error('请使用本机的听歌报告程序打开。');
