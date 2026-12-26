'use strict';
const $ = s => document.querySelector(s);
const all = s => [...document.querySelectorAll(s)];
const view = window.chrome?.webview;
const graph = $('#graph'), rows = $('#rows'), body = $('tbody');
const tabs = all('#tabs button'), periods = all('#periods button');
const more = $('#more'), menu = $('#options'), toast = $('#toast');
let report, tab='songs', active=0, pending='', queuedPeriod=null, toastTimer, frame, locked=false;
const columns={
  songs:['排名','歌曲','艺人','播放次数','累计时长'],
  artists:['排名','艺人','歌曲数','播放次数','累计时长'],
  plays:['播放结束','歌曲','艺人','来源','时长']
};
const total=()=>report?.[{songs:'songCount',artists:'artistCount',plays:'playCount'}[tab]]||0;
function element(tag,text){
  const node=document.createElement(tag);
  node.textContent=text;
  return node;
}
function notify(text) {
  clearTimeout(toastTimer);toast.textContent=text;toast.hidden=false;
  toastTimer=setTimeout(()=>toast.hidden=true,3600);
}
function request(type,period=report?.period??-1,offset=0) {
  if(!view)return;
  if(pending){
    if(type==='read'&&offset===0)queuedPeriod=period;
    else if(type!=='read')notify('正在处理，请稍后再试');
    return;
  }
  if(type!=='update')toast.hidden=true;
  pending=type;
  $('main').setAttribute('aria-busy','true');
  try{
    view.postMessage(type==='save'?'save|'+art.keepsake(report):[type,period,offset].join('|'));
  }catch(e){receive({error:type==='save'?'回顾生成失败，请重新打开面板':'无法读取本机记录'})}
}
function receive(d) {
  if(d.changed){
    // Avoid invalidating an in-progress comparison or paging through a stale snapshot.
    if(!pending&&!locked&&!rows.scrollTop&&!graph.matches(':hover,:focus')&&!document.hidden)request('update');
    return;
  }
  const action=pending;
  pending='';
  $('main').setAttribute('aria-busy','false');
  if(typeof d.recording==='boolean'){
    $('#record').disabled=false;
    $('#record').textContent=d.recording?'暂停记录':'开始记录';
    $('#status').textContent=d.writeError?'记录保存失败':d.recording?'正在记录':'记录已暂停';
    $('#status').toggleAttribute('data-error',!!d.writeError);
    $('#status').title=d.writeError||'听歌记录仅保存在本机';
  }
  if(queuedPeriod!==null){
    const period=queuedPeriod;queuedPeriod=null;
    request('read',period);
    const outcome=d.error||d.writeError||d.notice;
    if(outcome)notify(outcome);
    return;
  }
  if(d.error){
    if(!report){
      $('#headline').textContent='暂时无法读取记录';
      $('#emptyAction').textContent='重新读取';
      $('#emptyAction').hidden=false;
    }
    notify(d.error);return;
  }
  if(d.cancel)return;
  if(d.notice)notify(d.notice);
  if(!d.bins)return;
  if(d.offset){
    if(report.period!==d.period||report.end!==d.end||report.start!==d.start||report.playCount!==d.playCount){
      request('refresh');return;
    }
    for (const kind of Object.keys(columns)) {
      if (report[kind].length===d.offset) report[kind].push(...d[kind]);
    }
    appendRows();return;
  }
  // The user may have started exploring after a background refresh was dispatched.
  const updating=action==='update'&&report?.period===d.period;
  const position=updating?rows.scrollTop:0;
  const keepPoint=updating&&report.unit===d.unit&&(locked||graph.matches(':hover,:focus'));
  const label=keepPoint?report.bins[active]?.label:null;
  const index=label?d.bins.findIndex(b=>b.label===label):-1;
  report=d;
  locked=index>=0&&locked;
  periods.forEach(b=>b.setAttribute('aria-pressed',String(Number(b.dataset.period)===d.period)));
  renderCover();
  if(index>=0)point(index);
  renderTable();
  if(position)rows.scrollTop=position;
  if(action==='refresh')notify('已重新读取本机记录');
  if(d.writeError)notify(d.writeError);
}
function renderCover(){
  const d=report, empty=!d.playCount;
  $('#dates').textContent=art.dates(d);
  $('#headline').replaceChildren();
  $('#facts').replaceChildren();
  $('#emptyAction').hidden=!empty;
  graph.hidden=empty;
  $('#save').disabled=empty||!art.pic.naturalWidth;
  if(empty){
    $('#headline').textContent=d.period===1?'今天还没听歌':'这段时间没有记录';
    $('#facts').textContent=d.period===-1?(d.recording?'正在记录。播放音乐后，回顾会自动更新。':'开启本机记录，或通过右上角「…」导入 Spotify 历史。'):'换个时段，看看以前听过的歌。';
    $('#emptyAction').textContent=d.period===-1?(d.recording?'导入 Spotify 历史…':'开始记录'):'查看全部记录';
    active=0;draw();return;
  }
  const title=$('#headline');
  if(d.period===1) {
    const time=art.duration(d.totalMs), parts=time.split(' ');
    if(parts[0]==='<')title.append('今天听了 ',time);
    else title.append('今天听了',element('b',parts[0]),parts.slice(1).join(' '));
  }else title.append('有音乐的',element('b',art.fmt(d.days)),'天');
  const numbers=art.facts(d);
  if(d.period===1)numbers.shift();
  for (const label of numbers){
    const span=document.createElement('span');
    for(const part of label.split(/(\d[\d,]*)/g)) span.append(/^\d/.test(part)?element('strong',part):part.trimStart());
    $('#facts').append(span);
  }
  graph.setAttribute('aria-valuemax',d.bins.length);
  graph.setAttribute('aria-label',art.unit(d));
  point(art.peak(d));
}
function draw(){
  cancelAnimationFrame(frame);
  frame=requestAnimationFrame(()=>art.paint($('#art'),report,active,parseFloat(getComputedStyle(graph).left)));
}
function point(i){
  if(!report?.playCount)return;
  active=Math.max(0,Math.min(report.bins.length-1,i));
  const bin=report.bins[active];
  graph.setAttribute('aria-valuenow',active+1);
  graph.setAttribute('aria-valuetext',bin.label+'，'+art.duration(bin.ms));
  draw();
}
function byPointer(e){
  if(!report?.playCount)return;
  const box=graph.getBoundingClientRect();
  point(Math.floor((e.clientX-box.left)*report.bins.length/box.width));
}
graph.addEventListener('pointermove',e=>{if(!locked)byPointer(e)});
graph.addEventListener('pointerleave',()=>{if(!locked&&report)point(art.peak(report))});
graph.addEventListener('click',e=>{
  const before=active;byPointer(e);locked=!locked||active!==before;
});
graph.addEventListener('blur',()=>{locked=false;if(report)point(art.peak(report))});
graph.addEventListener('keydown',e=>{
  if(!report?.playCount)return;
  const moves={ArrowRight:active+1,ArrowUp:active+1,ArrowLeft:active-1,ArrowDown:active-1,
    Home:0,End:report.bins.length-1,Escape:art.peak(report)};
  if(!Object.hasOwn(moves,e.key))return;
  e.preventDefault();locked=e.key!=='Escape';point(moves[e.key]);
});
function content(row){
  if(tab==='plays')return [row.end.substring(2,16).replaceAll('-','.'),row.title,row.artist,
    row.source,art.duration(row.ms)];
  const details=tab==='songs'?[row.title,row.artist]:[row.artist,art.fmt(row.songCount)+' 首'];
  return [String(row.rank).padStart(2,'0'),...details,art.fmt(row.count),art.duration(row.ms)];
}
function appendRows(){
  const frag=document.createDocumentFragment();
  for (const row of (report?.[tab]||[]).slice(body.rows.length)){
    const tr=document.createElement('tr');
    content(row).forEach((t,i)=>{
      const cell=element('td',t);
      cell.title=tab==='plays'&&i===0?row.end:t;
      tr.append(cell);
    });
    frag.append(tr);
  }
  body.append(frag);
  $('#next').hidden=body.rows.length>=total();
}
function renderTable(){
  const log=tab==='plays';
  $('#list').setAttribute('aria-labelledby',tab);
  tabs.forEach(b=>{
    const selected=b.dataset.tab===tab;
    b.setAttribute('aria-selected',String(selected));b.tabIndex=selected?0:-1;
  });
  $('#sort').textContent=log?'按结束时间倒序':'按累计时长排序';
  $('table').className=tab;
  $('colgroup').replaceChildren(...columns[tab].map(()=>document.createElement('col')));
  $('thead tr').replaceChildren(...columns[tab].map((name,i)=>{
    const th=element('th',name);th.scope='col';
    if(i===(log?0:4))th.setAttribute('aria-sort','descending');
    return th;
  }));
  body.replaceChildren();
  rows.scrollTop=0;
  $('#message').hidden=!!total();
  $('#message').textContent=report?'这个时段暂无播放记录':'';
  appendRows();
}
function nextPage(){
  if(report&&body.rows.length<total()) request('read',report.period,body.rows.length);
}
$('#next').onclick=nextPage;
rows.onscroll=()=>{if(rows.scrollTop+rows.clientHeight>=rows.scrollHeight-60)nextPage()};
tabs.forEach((b,i)=>{
  b.onclick=()=>{if(tab!==b.dataset.tab){tab=b.dataset.tab;renderTable()}};
  b.onkeydown=e=>{
    const keys={ArrowLeft:(i+2)%3,ArrowRight:(i+1)%3,Home:0,End:2};
    if(!Object.hasOwn(keys,e.key))return;
    e.preventDefault();const target=tabs[keys[e.key]];target.focus();target.click();
  };
});
periods.forEach(b=>b.onclick=()=>request('read',Number(b.dataset.period)));
function toggle(open,focus=false) {
  menu.hidden=!open;more.setAttribute('aria-expanded',String(open));
  if(focus)(open?menu.querySelector('button:enabled'):more).focus();
}
more.onclick=()=>toggle(menu.hidden,true);
menu.onkeydown=e=>{
  if(e.key==='Escape'){toggle(false,true);return}
  if(!['ArrowUp','ArrowDown'].includes(e.key))return;
  e.preventDefault();const items=all('#options button:enabled');
  items[(items.indexOf(document.activeElement)+(e.key==='ArrowUp'?-1:1)+items.length)%items.length].focus();
};
document.addEventListener('pointerdown',e=>{if(!e.target.closest('.tools'))toggle(false)});
document.addEventListener('focusin',e=>{if(!menu.contains(e.target)&&e.target!==more)toggle(false)});
$('#info').onclick=()=>{toggle(false,true);$('#help').showModal()};
for(const a of ['refresh','record','import','clear','save','reports']) $('#'+a).onclick=()=>{if(!menu.hidden)toggle(false,true);request(a)};
$('#emptyAction').onclick=()=>!report?request('refresh'):report.period===-1?request(report.recording?'import':'record'):request('read',-1);
new ResizeObserver(()=>{
  $('table').style.setProperty('--gut',rows.offsetWidth-rows.clientWidth+'px');
  draw();
}).observe(document.body);
art.pic.onload=()=>{$('#save').disabled=!report?.playCount;draw()};
art.pic.onerror=()=>notify('岛屿插画加载失败，请检查面板文件');
graph.hidden=true;
renderTable();
if(view){
  view.addEventListener('message',e=>receive(e.data));
  request('read');
}else{
  $('#headline').textContent='请打开听歌统计面板';
  $('#facts').textContent='从词岛或托盘菜单打开「听歌统计」。';
  all('button').forEach(b=>b.disabled=true);
}
