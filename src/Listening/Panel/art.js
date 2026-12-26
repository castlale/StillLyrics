'use strict';
const art = (() => {
  const pic = new Image();
  pic.src = 'nightfall.png';
  const sans = '"HarmonyOS Sans SC","Microsoft YaHei UI",sans-serif';
  const book = '"Noto Serif SC","STSong",serif';
  const gold = '#ffd093';
  const fmt = n => n.toLocaleString('en-US');
  function duration(ms) {
    const sec = Math.floor(ms / 1000), m = Math.floor((sec + 30) / 60);
    const two = n => String(n).padStart(2,'0');
    if (ms < 1000) return ms ? '< 1 秒' : '0 秒';
    if (sec < 60) return sec + ' 秒';
    if (sec < 3600) return Math.floor(sec / 60)+' 分 '+two(sec%60)+' 秒';
    return fmt(Math.floor(m/60))+' 小时 '+two(m%60)+' 分';
  }
  const dates = d => (d.start===d.end?d.start:d.start+'  —  '+d.end).replaceAll('-','.');
  const unit = d => ({'小时':'分时','天':'每日','月':'每月','年':'每年'})[d.unit]+'听歌时长';
  const peak = d => d.bins.reduce((p,b,i) => b.ms > d.bins[p].ms?i:p,0);
  const facts = d => [duration(d.totalMs),fmt(d.playCount)+' 次播放',fmt(d.songCount)+' 首歌',fmt(d.artistCount)+' 位艺人'];
  const clamp = (v,a,b) => Math.max(a,Math.min(v,b));
  function scene(g,w,h,d,active) {
    const iw = Math.min(w, h*3.23), left = w-iw, ih=iw/3, cy=h*.237, top=cy-ih*.246;
    const cx = left + iw*.64635, r = iw*.02995;
    g.fillStyle = '#0b1a31'; g.fillRect(0,0,w,h);
    if (pic.naturalWidth) g.drawImage(pic,left,top,iw,ih);
    if (left>0) {
      const edge = g.createLinearGradient(left,0,left+iw*.4,0);
      edge.addColorStop(0,'#0b1a31');edge.addColorStop(1,'#0b1a3100');
      g.fillStyle=edge;g.fillRect(left,0,iw*.4,h);
    }
    const wash = g.createLinearGradient(0,h*.5,0,Math.min(top+ih,h));
    wash.addColorStop(0,'#0a192e00');wash.addColorStop(.48,'#0a192eb3');wash.addColorStop(1,'#0d1a2c');
    g.fillStyle=wash;g.fillRect(0,0,w,h);
    if (top>0) {
      const sky = g.createLinearGradient(0,top,0,top+h*.08);
      sky.addColorStop(0,'#0b1a31');sky.addColorStop(1,'#0b1a3100');
      g.fillStyle=sky;g.fillRect(0,top,w,h*.08);
    }
    if (!d?.playCount || !pic.naturalWidth) return;
    // The shortest nonzero stroke stays visible. Dates without plays leave gaps.
    const high = d.bins[peak(d)].ms;
    const glow = g.createRadialGradient(cx,cy,r,cx,cy,2.38*r);
    glow.addColorStop(0,'#ffb45f4a');glow.addColorStop(1,'#ff9a3b00');
    g.fillStyle=glow;g.fillRect(cx-2.4*r,cy-2.4*r,4.8*r,4.8*r);
    g.save();g.translate(cx,cy);
    const n = d.bins.length;
    g.lineCap = 'round';
    for(let i=0;i<n;i++){
      const a = i * 2 * Math.PI/n-Math.PI/2, c=Math.cos(a), s=Math.sin(a);
      const ratio = high ? d.bins[i].ms / high : 0;
      if(!ratio && i!==active) continue;
      const base = r * 1.23 + 1, len=ratio ? 1.6+ratio*r*.84 : 0;
      const tip=base+len;
      g.lineWidth=clamp(3.6*r/n,1,2.2);
      g.strokeStyle= i===active ? '#fff3cb' : 'rgba(255,205,139,'+(.6+.4*ratio)+')';
      g.beginPath();g.moveTo(c*base,s*base);g.lineTo(c*tip,s*tip);g.stroke();
      if (i===active) {
        g.fillStyle='#fff2cf';g.shadowColor='#ffba63';g.shadowBlur=5;
        g.beginPath();g.arc(c*(tip+3),s*(tip+3),2.1,0,2*Math.PI);g.fill();g.shadowBlur=0;
      }
    }
    g.restore();
  }
  function timeline(g,w,h,pad,d,active) {
    if (!d?.playCount) return;
    const n=d.bins.length, maxIndex=peak(d), high=d.bins[maxIndex].ms;
    const f=clamp(Math.min(w/68,h/22),11,16);
    const base=Math.round(h-f*2.6), top=Math.round(h*.714);
    const available=w-pad*2, step=available/n, bw=clamp(step*.60,1.1,Math.min(w/44,19));
    const center=i=>pad+(i+.5)*step;
    const valueY=i=>base-(high ? d.bins[i].ms/high : 0)*(base-top);
    const textY=top-f*.89;
    g.font='500 '+f+'px '+sans;g.textBaseline='alphabetic';g.fillStyle='#c5d4e6';
    g.fillText(unit(d),pad,textY);
    const labelStart=pad+g.measureText(unit(d)).width+14;
    const gradient=g.createLinearGradient(0,top,0,base);
    gradient.addColorStop(0,'#e6f2ff');gradient.addColorStop(.77,'#9bbad8');gradient.addColorStop(1,'#7091b3');
    g.fillStyle='#afc8e64f';g.fillRect(pad,base,w-2*pad,1);
    d.bins.forEach((b,i)=>{
      if (!b.ms) return;
      const y=Math.min(base-1,valueY(i));
      const marked=i===active, isPeak = b.ms===high;
      g.fillStyle = marked?'#ffcf91':isPeak?'#d2a56f':gradient;
      if(marked){g.shadowColor='#ffc47196';g.shadowBlur=8}
      g.fillRect(center(i)-bw/2,y,bw,base-y);
      g.shadowBlur=0;
    });
    // Move the annotation at the edges and retain the real location with a leader.
    const x=center(active), item=d.bins[active];
    const tied=d.bins.filter(b=>b.ms===high).length>1;
    const annotation=(item.ms===high?(tied?'并列最高  ':'最高  '):'')+item.label+'   '+duration(item.ms);
    g.font='600 '+f+'px '+sans;
    const tw=g.measureText(annotation).width, tx=clamp(x-tw/2,labelStart,w-pad-tw);
    g.fillStyle=gold;g.shadowColor='#001023';g.shadowBlur=3;g.fillText(annotation,tx,textY);g.shadowBlur=0;
    const anchor=clamp(x,tx+3,tx+tw-3), y=Math.min(base,valueY(active));
    g.strokeStyle='#ffd093c9';g.lineWidth=1;
    g.beginPath();g.moveTo(anchor,textY+4);g.lineTo(x,top-3);g.lineTo(x,y);g.stroke();
    g.beginPath();g.arc(x,y,2.3,0,2*Math.PI);g.fill();
    const ticks=Math.max(2,Math.min(n,Math.floor(available/(d.unit==='月'?62:80))));
    g.font='400 '+(f-.5)+'px "Segoe UI",'+sans;
    for(let j=0;j<Math.min(n,ticks);j++) {
      const i=Math.round(j*(n-1)/(ticks-1));
      const t=d.bins[i].label, len=g.measureText(t).width;
      g.fillStyle=i===active?gold:'#b4c4d7';
      g.fillText(t,clamp(center(i)-len/2,pad,w-pad-len),base+f*1.58);
    }
  }
  function paint(canvas,d,active,pad) {
    const w=canvas.clientWidth,h=canvas.clientHeight,s=window.devicePixelRatio||1;
    if(!w||!h)return;
    if (canvas.width!==Math.round(w*s)||canvas.height!==Math.round(h*s)){
      canvas.width=Math.round(w*s);canvas.height=Math.round(h*s);
    }
    const g=canvas.getContext('2d',{alpha:false});
    g.setTransform(s,0,0,s,0,0);g.textAlign='left';
    scene(g,w,h,d,active);
    timeline(g,w,h,pad,d,active);
  }
  function keepsake(d) {
    const canvas=document.createElement('canvas'),w=900,h=360,p=37;
    canvas.width=2160; canvas.height=864;
    const g=canvas.getContext('2d',{alpha:false});
    g.scale(2.4,2.4);g.imageSmoothingQuality='high';
    scene(g,w,h,d,peak(d));
    timeline(g,w,h,p,d,peak(d));
    function write(text,x,y,font,color){
      g.fillStyle=color;g.font=font;g.fillText(text,x,y);return x+g.measureText(text).width;
    }
    let x=write('听 歌 回 顾',p,49,'600 14px '+sans,gold);
    write('—    '+dates(d),x+16,49,'500 14px '+sans,'#dae4ef');
    x=write('有音乐的',p,139,'600 38px '+book,'#fff3de');
    x=write(fmt(d.days),x+14,139,'500 74px '+book,gold);
    write('天',x+14,139,'600 38px '+book,'#fff3de');
    write(facts(d).join('     '),p,185,'500 16px '+sans,'#fff1df');
    g.textAlign='right';write('StillLyrics',w-p,42,'italic 17px Georgia','#f4dfbf');
    return canvas.toDataURL('image/png').split(',')[1];
  }
  return {pic,fmt,duration,dates,unit,peak,facts,paint,keepsake};
})();
