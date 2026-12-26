'use strict';
// A single canvas is both the preview and the file. No playback rows or names
// are used in the illustration, charts or decorative texture.
const poster=(()=>{
  const W=1200,H=1920, TAU=2*Math.PI;
  const {fmt,duration}=art;
  const book='"Noto Serif SC","Source Han Serif SC","STSong",serif';
  const sans='"HarmonyOS Sans SC","Microsoft YaHei UI",sans-serif';
  const num='"Times New Roman","Noto Serif SC",serif';
  const palette={
    year:{label:'年报',dark:'#0a1b33',highlight:'#ffce88',ink:'#152d46',accent:'#ae4825',paper:'#faf3e5',shift:0},
    quarter:{label:'季报',dark:'#082b35',highlight:'#ffda8e',ink:'#113c42',accent:'#126f67',paper:'#f6f4e6',shift:-29},
    month:{label:'月报',dark:'#241c3a',highlight:'#ffcaac',ink:'#302a4e',accent:'#ac454a',paper:'#fcf1e8',shift:32}
  };
  const two=n=>String(n).padStart(2,'0');
  const short=iso=>iso.slice(5).replace('-','.');
  const yearOf=d=>Number(d.start.slice(0,4));
  const range=d=>short(d.first)+' — '+short(d.last)+' 有记录'+(d.ongoing?' · 截至 '+short(d.end):'');
  function seeded(seed){
    return ()=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed/4294967296};
  }
  function paperGrain(){
    const tile=document.createElement('canvas');
    tile.width=tile.height=384;
    const ctx=tile.getContext('2d'), random=seeded(293);
    for(let i=0;i<4600;i++){
      ctx.fillStyle=i%2?'#88664b10':'#684c370d';
      const side=i%3?1:2;
      ctx.fillRect(Math.floor(random()*384),Math.floor(random()*384),side,side);
    }
    return tile;
  }
  const grain=paperGrain();
  function draw(canvas,d,names,sheet='review'){
    const g=canvas.getContext('2d',{alpha:false,willReadFrequently:true});
    const c=palette[d.kind], light='#fff6e7', months=d.months.filter(m=>m.ms);
    const random=seeded(17);
    const peak=values=>values.indexOf(Math.max(...values));
    function line(x1,y1,x2,y2,color,width=2){
      g.beginPath();g.moveTo(x1,y1);g.lineTo(x2,y2);g.lineWidth=width;g.strokeStyle=color;g.stroke();
    }
    function circle(x,y,r,color,width=0){
      g.beginPath();g.arc(x,y,r,0,TAU);
      if(width){g.lineWidth=width;g.strokeStyle=color;g.stroke()}
      else{g.fillStyle=color;g.fill()}
    }
    function type(text,x,y,size,face=sans,color=c.ink,weight=500,align='left',limit=W){
      g.font=weight+' '+size+'px '+face;
      g.fillStyle=color;g.textAlign=align;
      g.fillText(text,x,y,limit>0?limit:W);
      return Math.min(limit>0?limit:W,g.measureText(text).width);
    }
    function star(x,y,r,color){
      g.fillStyle=color;
      g.beginPath();
      g.moveTo(x,y-r);g.quadraticCurveTo(x,y,x+r*.78,y);
      g.quadraticCurveTo(x,y,x,y+r);g.quadraticCurveTo(x,y,x-r*.78,y);
      g.quadraticCurveTo(x,y,x,y-r);g.fill();
    }
    function glow(x,y,r,color){
      const fill=g.createRadialGradient(x,y,0,x,y,r);
      fill.addColorStop(0,color);fill.addColorStop(1,color.slice(0,7)+'00');
      circle(x,y,r,fill);
    }
    function paintSky(){
      g.fillStyle=c.dark;g.fillRect(0,0,W,H);
      // Keep both real light sources visible in the vertical crop.
      const scale=.825, left=-428, top=132;
      g.save();
      if(c.shift)g.filter='hue-rotate('+c.shift+'deg)';
      g.drawImage(art.pic,left,top,2172*scale,724*scale);
      g.restore();
      const sky=g.createLinearGradient(0,top,0,top+155);
      sky.addColorStop(0,c.dark);sky.addColorStop(1,c.dark+'00');
      g.fillStyle=sky;g.fillRect(0,top,W,156);
      const sea=g.createLinearGradient(0,515,0,724);
      sea.addColorStop(0,c.dark+'00');sea.addColorStop(1,c.dark);
      g.fillStyle=sea;g.fillRect(0,515,W,260);
      const shade=g.createLinearGradient(0,0,560,0);
      shade.addColorStop(0,c.dark+'d1');shade.addColorStop(1,c.dark+'00');
      g.fillStyle=shade;g.fillRect(0,0,560,790);
      for(let i=0;i<380;i++){
        let x=random()*W,y=random()*442;
        if((y<112&&(x<380||x>665))||(x<500 && y>126)||(x>920 && y>260)||Math.hypot(x-730,y-280)<145)continue;
        g.globalAlpha=.22+random()*.6;
        if(i%37===0)star(x,y,6+random()*5,light);
        else circle(x,y,.55+random()*1.55,light);
      }
      g.globalAlpha=1;
      const x=left+1404*scale,y=top+179*scale;
      glow(x,y,185,'#ffbd5a73');
      glow(left+1730*scale,top+218*scale,92,'#ffd47266');
      // Clockwise, one ray per hour starting at midnight.
      const high=Math.max(...d.hours);
      g.save();g.translate(x,y);g.lineCap='round';
      circle(0,0,64,c.highlight+'aa',1.7);
      circle(0,0,130,c.highlight+'52',1);
      d.hours.forEach((ms,i)=>{
        const a=i*TAU/24-Math.PI/2,dx=Math.cos(a),dy=Math.sin(a);
        if(!ms){circle(dx*73,dy*73,2,c.highlight+'60');return}
        const len=76+ms/high*49;
        line(72*dx,72*dy,len*dx,len*dy,ms===high?light:c.highlight,4.2);
        if(ms===high)star((len+11)*dx,(len+11)*dy,9,light);
      });
      g.restore();
      star(555,335,11,c.highlight);star(923,159,12,c.highlight);
      star(880,210,6,light);
    }
    function heading(){
      // Waveform mark from the listening panel.
      g.save();g.lineCap='round';
      [8,23,40,30,16,7].forEach((h,i)=>line(77+i*9,77-h/2,77+i*9,77+h/2,c.highlight,5));
      g.restore();
      type('StillLyrics',140,91,45,'Georgia',light,'italic');
      const edition=d.kind==='month'?yearOf(d)+' 年 '+d.months[0].month+' 月':
        d.kind==='quarter'?yearOf(d)+' 年 第'+'一二三四'[Number(d.key.at(-1))-1]+'季度':yearOf(d)+' 年';
      type(edition+'   /   听歌'+(sheet==='review'?c.label:'分析'),1126,87,31,sans,light,500,'right');
      if(sheet==='insights')return;
      let intro='这一年，音乐陪了我',value=d.days,unit='天';
      if(d.kind==='quarter'){
        if(months.length===3 && d.sharedSongs>0){
          intro='三个月都在听的歌';value=d.sharedSongs;unit='首';
        }else intro='这一季，音乐陪了我';
      }
      if(d.kind==='month'){
        if(d.streak.days>1){intro='这个月，我连续听了';value=d.streak.days}
        else intro='这个月，音乐陪了我';
      }
      type(intro,73,222,47,book,light,600,'left',482);
      const len=type(fmt(value),65,449,249,num,c.highlight,400,'left',417);
      type(unit,86+len,438,74,book,light,600,'left',90);
      type(range(d),78,530,33,sans,light,400);
      const total=duration(d.totalMs);
      const list=[[total,'听歌时长'],[fmt(d.playCount),'播放次数'],[fmt(d.songCount),'听过的歌'],[fmt(d.artistCount),'听过的艺人']];
      const pos=[226,536,796,1021];
      list.forEach(([t,label],i)=>{
        if(i)line([0,409,670,915][i],634,[0,409,670,915][i],721,'#ffffff40',1.5);
        type(t,pos[i],673,i?57:40,i?num:book,light,i?400:600,'center',i?192:332);
        type(label,pos[i],727,29,sans,'#e2e4e5',400,'center',188);
      });
    }
    function paper(){
      // Printed edge where the illustration meets the listening calendar.
      g.fillStyle=c.paper;
      g.beginPath();g.moveTo(0,H);g.lineTo(0,793);
      for(let x=0;x<=W;x+=3)g.lineTo(x,791+random()*5+Math.sin(x/55)*2);
      g.lineTo(W,H);g.fill();
      g.fillStyle=g.createPattern(grain,'repeat');
      g.fillRect(0,800,W,H-800);
    }
    function chapter(title,caption){
      star(91,895,20,c.accent);
      type(title,128,913,50,book,c.ink,700);
      type(caption,1128,908,32,sans,c.accent,600,'right',630);
    }
    function yearChart(){
      const best=months[peak(months.map(m=>m.ms))];
      const tied=months.filter(m=>m.ms===best.ms).length>1;
      chapter('听歌年历',best.month+' 月'+(tied?'并列':'')+'听得最久   '+duration(best.ms));
      const max=Math.max(...d.daily), n=months.length;
      const rows=n<=5?1:2, cols=Math.ceil(n/rows), block=1056/cols;
      const pitch=rows===1?Math.min(35,block/7.65):19;
      const year=yearOf(d);
      months.forEach((m,i)=>{
        const first=Date.UTC(year,m.month-1,1);
        const start=(first-Date.UTC(year,0,1))/86400000;
        const end=(Date.UTC(year,m.month,1)-first)/86400000;
        const offset=(new Date(first).getUTCDay()+6)%7;
        const x=72+(i%cols+.5)*block,y=(rows===1?1007:981)+Math.floor(i/cols)*178;
        type(m.month+' 月',x,y,rows===1?36:28,sans,m.ms===best.ms?c.accent:c.ink,600,'center',130);
        for(let j=0;j<end&&j+start<d.daily.length;j++){
          const ms=d.daily[j+start],v=ms/max;
          const px=x+((j+offset)%7-3)*pitch,py=y+pitch*(1.3+Math.floor((j+offset)/7));
          const r=pitch*.35;
          if(!ms)circle(px,py,r*.72,c.ink+'55',1.5);
          else{
            g.globalAlpha=.35+.65*Math.sqrt(v);
            circle(px,py,r,v>.60?c.accent:c.ink);
            g.globalAlpha=1;
          }
        }
      });
      type(n+' 个月有记录    ○  当天无记录',74,1340,29,sans,c.ink,500);
      type('短',894,1340,28,sans,c.ink,500);
      [c.ink+'66',c.ink+'aa',c.ink+'e5',c.accent].forEach((color,i)=>circle(953+i*39,1329,12,color));
      type('长',1128,1340,28,sans,c.ink,500,'right');
    }
    function quarterChart(){
      const max=Math.max(...d.daily);
      chapter('每月听了多久',d.days+' 天有音乐   ·   每一格代表一天');
      const gap=1056/d.months.length;
      let day=0;
      d.months.forEach((m,i)=>{
        const count=new Date(Date.UTC(yearOf(d),m.month,0)).getUTCDate();
        const x=72+(i+.5)*gap,y=1110;
        const bars=d.daily.slice(day,day+count);
        day+=count;
        g.save();g.translate(x,y);g.lineCap='round';
        circle(0,0,78,c.ink+'3d',1.5);
        bars.forEach((ms,k)=>{
          let a=k*TAU/count-Math.PI/2,dx=Math.cos(a),dy=Math.sin(a),l=92+ms/max*53;
          if(ms)line(dx*87,dy*87,dx*l,dy*l,ms===max?'#c46532':c.accent,8);
          else circle(89*dx,89*dy,3,c.ink+'55');
        });
        type(m.month+'月',0,15,43,book,c.ink,600,'center',147);
        g.restore();
        type(m.ms?duration(m.ms):'无记录',x,1301,34,sans,c.ink,600,'center',gap-12);
        if(m.ms)type(m.days+' 天    '+fmt(m.songCount)+' 首',x,1350,29,sans,c.accent,500,'center',gap-12);
      });
    }
    function monthChart(){
      const h=peak(d.hours), max=d.hours[h];
      const tied=d.hours.filter(v=>v===max).length>1;
      chapter('一天里的音乐',two(h)+':00 – '+two(h+1)+':00  '+(tied?'并列':'')+'听得最久');
      const base=1209;
      const x=i=>94+i*44;
      line(72,base,1128,base,c.ink+'42');
      d.hours.forEach((ms,i)=>{
        if(!ms)return;
        const height=Math.max(5,207*ms/max);
        g.fillStyle=ms===max?c.accent:c.ink;
        g.beginPath();g.roundRect(x(i)-13,base-height,26,height,[13,13,0,0]);g.fill();
        if(ms===max)star(x(i),base-height-24,15,c.accent);
      });
      [0,6,12,18,23].forEach(i=>type(two(i)+' 时',x(i),1262,28,sans,c.ink,500,'center',98));
      type(d.days+' 天有音乐    ·    听歌日均 '+duration(Math.round(d.totalMs/d.days)),73,1340,30,sans,c.ink,500,'left',685);
      type('按播放结束时段累计',1128,1340,28,sans,c.ink,400,'right');
    }
    function record(){
      // A small pressed record with the same island on the label.
      g.save();g.translate(223,1583);
      g.shadowColor='#10192440';g.shadowBlur=22;g.shadowOffsetY=11;
      circle(0,0,150,'#0a1521');
      g.shadowBlur=g.shadowOffsetY=0;
      const sheen=g.createConicGradient(.3,0,0);
      ['#101b29',c.ink,'#0e1726','#465367','#131e2e','#0c1723',c.ink,'#516071','#1b2c39','#101b29'].forEach((v,i)=>sheen.addColorStop(i/9,v));
      circle(0,0,147,sheen);
      for(let r=63;r<147;r+=3)circle(0,0,r,'#fff4e12e',.86);
      for(let r=64;r<146;r+=21)circle(0,0,r,'#080f2080',2.6);
      circle(0,0,59,c.highlight);
      g.save();
      g.beginPath();g.arc(0,0,54,0,TAU);g.clip();
      g.drawImage(art.pic,1275,20,655,655,-54,-54,108,108);
      g.restore();
      circle(0,0,8,c.paper);
      g.restore();
    }
    function label(text,width,size=34){
      g.font='600 '+size+'px '+sans;
      if(g.measureText(text).width<=width)return text;
      const chars=Array.from(text);
      let len=0,high=chars.length;
      while(len<high){
        const mid=Math.ceil((len+high)/2);
        if(g.measureText(chars.slice(0,mid).join('')+'…').width<=width)len=mid;
        else high=mid-1;
      }
      return chars.slice(0,len).join('')+'…';
    }
    function credit(track,width,size){
      if(!track.title)return label(track.artist,width,size);
      const who=label(track.artist,width*.43,size),suffix=' · '+who;
      return label(track.title,width-g.measureText(suffix).width,size)+suffix;
    }
    function tiedNames(rows){
      const groups=rows.map(([,top])=>top.leaders||[top]);
      // Reserve space for each category before distributing spare lines to ties.
      const n=[1,1,1];
      for(let remaining=4;remaining>0;remaining--){
        const i=n.findIndex((v,j)=>v<groups[j].length);
        if(i<0)break;
        n[i]++;
      }
      const pitch=Math.min(48,Math.floor(310/n.reduce((a,b)=>a+b)));
      const slack=(372-pitch*n.reduce((a,b)=>a+b))/3;
      let y=1393;
      rows.forEach(([title,top,value],i)=>{
        const height=n[i]*pitch+slack,mid=y+height/2;
        if(i)line(74,y,1126,y,c.ink+'32',1.4);
        const more=top.ties>n[i], room=height>100&&top.ties>1;
        type(title,74,mid-(room?20:4),25,sans,c.ink,500,'left',252);
        type(value+(room||top.ties===1?'':' · '+fmt(top.ties)+(i===2?' 位':' 首')+'并列'),74,mid+(room?14:27),30,sans,c.accent,600,'left',252);
        if(room)type(fmt(top.ties)+(i===2?' 位':' 首')+'并列'+(more?'，列出 '+n[i]+' 项':''),74,
          mid+42,23,sans,c.ink,400,'left',252);
        groups[i].slice(0,n[i]).forEach((t,j)=>{
          const baseline=mid+(j-(n[i]-1)/2)*pitch+11;
          type(credit(t,790,32),337,baseline,32,sans,c.ink,600,'left',790);
        });
        y+=height;
      });
    }
    function highlights(){
      line(74,1391,1126,1391,c.ink+'40');
      const rows=[
        ['播放最多的歌',d.topPlays,fmt(d.topPlays.count)+' 次'],
        ['听过天数最多的歌',d.topDays,d.topDays.days+' 天'],
        ['听得最久的艺人',d.topArtist,duration(d.topArtist.ms)]
      ];
      const ties=names&&rows.some(([,top])=>top.ties>1);
      if(ties)tiedNames(rows);
      else record();
      if(!ties)rows.forEach(([key,top,value],i)=>{
        const y=1480+i*108;
        if(i)line(427,y-68,1126,y-68,c.ink+'27',1.5);
        const caption=key+(top.ties>1?' · '+fmt(top.ties)+(i<2?' 首':' 位')+'并列':'');
        if(names){
          type(caption,428,y-17,26,sans,c.ink,400,'left',378);
          type(credit(top,687,34),428,y+27,34,sans,c.ink,600,'left',690);
        }else type(caption,428,y+5,34,sans,c.ink,500,'left',i===2?378:475);
        type(value,1127,y+(names?-12:6),names?31:37,book,c.accent,700,'right',302);
      });
      let note='';
      if(d.kind==='year' && d.streak.days>1){
        note=short(d.streak.start)+' — '+short(d.streak.end)+'    连续 '+d.streak.days+' 天有音乐相伴';
      }else if(d.kind==='quarter'&&d.sharedArtists&&months.length===3){
        note='有 '+fmt(d.sharedArtists)+' 位艺人，三个月我都在听';
      }else if(d.repeatSongs){
        note='有 '+fmt(d.repeatSongs)+' 首歌，在不同的日子里又响起';
      }else note='有音乐的日子，平均听了 '+duration(Math.round(d.totalMs/d.days));
      line(74,1772,1126,1772,c.ink+'40');
      type(note,74,1856,36,book,c.ink,600,'left',860);
      const max=Math.max(...d.hours);
      g.save();g.lineCap='round';
      d.hours.forEach((v,i)=>{
        const x=950+i*7.5,half=2+v/max*29;
        line(x,1840-half,x,1840+half,c.accent,4.8);
      });
      g.restore();
    }
    g.save();
    paintSky();heading();paper();
    if(sheet==='insights'){
      insights.draw(d,names,{g,c,book,sans,num,light,type,line,star,record,label,credit,range,chapter});
    }else{
      if(d.kind==='year')yearChart();
      else if(d.kind==='quarter')quarterChart();
      else monthChart();
      highlights();
    }
    g.restore();
  }
  return {draw};
})();
