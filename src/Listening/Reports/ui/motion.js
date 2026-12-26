'use strict';
// A deterministic ten-second score. All sizes are in the 1200 × 1920 print
// space. Only static scenery and record grooves are cached, never the text.
const storyMotion=(()=>{
  const W=1200,H=1920,TAU=Math.PI*2, seconds=10;
  const serif='"Noto Serif SC","Songti SC","SimSun",serif',sans='"HarmonyOS Sans SC","Microsoft YaHei UI",sans-serif';
  const cream='#fff5e2',mute='#c3d3e1';
  const themes={
    month:['#211b37','#ffc3a0','#eb8d9e',28],
    quarter:['#0a2734','#ffcf8a','#70d4bc',-24],
    year:['#0a192f','#ffcf8b','#82b9ea',0]
  };
  function layer(w,h){
    const a=document.createElement('canvas');a.width=w;a.height=h;return a.getContext('2d');
  }
  function circle(g,x,y,r,color,weight=0){
    g.beginPath();g.arc(x,y,r,0,TAU);
    if(weight){g.lineWidth=weight;g.strokeStyle=color;g.stroke()}
    else{g.fillStyle=color;g.fill()}
  }
  function glow(g,x,y,r,color){
    const fill=g.createRadialGradient(x,y,0,x,y,r);
    fill.addColorStop(0,color);fill.addColorStop(1,color.slice(0,7)+'00');circle(g,x,y,r,fill);
  }
  function line(g,x,y,a,b,color,width=2){
    g.beginPath();g.moveTo(x,y);g.lineTo(a,b);g.lineWidth=width;g.strokeStyle=color;g.stroke();
  }
  function star(g,x,y,r,color){
    g.beginPath();g.moveTo(x,y-r);g.quadraticCurveTo(x,y,x+.75*r,y);g.quadraticCurveTo(x,y,x,y+r);
    g.quadraticCurveTo(x,y,x-.75*r,y);g.quadraticCurveTo(x,y,x,y-r);g.fillStyle=color;g.fill();
  }
  const clamp=x=>Math.max(0,Math.min(1,x));
  const ease=x=>1-Math.pow(1-clamp(x),3);
  function backdrop(d){
    const [navy,gold,tint,hue]=themes[d.kind],g=layer(W,H);
    g.fillStyle=navy;g.fillRect(0,0,W,H);
    g.save();
    if(hue)g.filter='hue-rotate('+hue+'deg)';
    g.drawImage(art.pic,-1161,246,2172*1.13,724*1.13);
    g.restore();
    const mask=g.createLinearGradient(0,230,0,1050);
    for(const [stop,opacity] of [[0,'ff'],[.26,'00'],[.61,'00'],[.97,'ff'],[1,'ff']])mask.addColorStop(stop,navy+opacity);
    g.fillStyle=mask;g.fillRect(0,230,W,838);
    glow(g,427,443,397,gold+'66');glow(g,793,490,104,'#ffd1847f');
    glow(g,1095,1407,690,tint+'14');
    let seed=19;
    const rand=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296);
    for(let i=0;i<170;i++){
      const x=rand()*W,y=160+rand()*424;
      if(y>423&&x>665)continue;
      circle(g,x,y,.5+rand()*1.85,i%2?cream+'77':gold+'99');
    }
    for(let i=0;i<70000;i++){
      g.fillStyle=i%2?'#f3ecde09':'#0000000e';
      g.fillRect(rand()*W,rand()*H,1.5,1.5);
    }
    return g.canvas;
  }
  function vinyl(kind){
    const [,gold,tint]=themes[kind],g=layer(560,560);
    g.translate(280,280);
    const shade=g.createConicGradient(-.36,0,0);
    ['#08131e','#1b3248','#668096','#152c45','#07111c','#102036','#09101b','#13283e','#51667a','#1f3a57','#050d16','#102236','#08131e'].forEach((s,i)=>shade.addColorStop(i/12,s));
    circle(g,0,0,260,'#071019');circle(g,0,0,256,shade);circle(g,0,0,258,gold+'dd',2);
    for(let r=94;r<253;r+=3)circle(g,0,0,r,r%5?cream+'42':'#090f1f',1.2);
    for(let r=100;r<250;r+=26)circle(g,0,0,r,'#0b142f77',4);
    circle(g,0,0,93,'#071625');circle(g,0,0,88,gold);circle(g,0,0,81,'#0a2135');
    g.save();g.beginPath();g.arc(0,0,77,0,TAU);g.clip();
    g.drawImage(art.pic,1266,16,693,693,-78,-78,156,156);g.restore();
    circle(g,0,0,78,tint,2);circle(g,0,0,13,gold);circle(g,0,0,7,'#081525');
    return g.canvas;
  }
  function create(d,names,story,dates){
    const [navy,gold,tint]=themes[d.kind];
    const sky=backdrop(d),disc=vinyl(d.kind),track=story.track;
    function draw(g,t){
      const x=427,y=454;
      g.save();g.setTransform(g.canvas.width/W,0,0,g.canvas.height/H,0,0);
      g.drawImage(sky,0,0);
      g.lineCap='round';
      function text(value,x,y,size,width,color=cream,font=sans,weight=500,align='left',min=.78){
        let px=size;
        g.font=weight+' '+px+'px '+font;g.textAlign=align;g.fillStyle=color;
        const str=String(value);
        if(g.measureText(str).width>width){
          px=Math.max(Math.floor(size*min),Math.floor(px*width/g.measureText(str).width));
          g.font=weight+' '+px+'px '+font;
        }
        let label=str;
        if(g.measureText(label).width>width){
          const a=Array.from(str);let l=0,r=a.length;
          while(l<r){
            const mid=Math.ceil((l+r)/2);
            if(g.measureText(a.slice(0,mid).join('')+'…').width<=width)l=mid;else r=mid-1;
          }
          label=a.slice(0,l).join('')+'…';
        }
        g.fillText(label,x,y,width);return g.measureText(label).width;
      }
      function section(time,fn){
        const u=ease((t-time)/.96);
        if(!u)return;
        g.save();g.globalAlpha=u;g.translate(0,28*(1-u));fn(u);g.restore();
      }
      // The beacon, water and groove highlights move independently of the print.
      const flash=.55+.45*Math.cos(t*TAU/5);
      g.save();g.translate(794,491);g.rotate(-.24+.22*Math.sin(TAU*t/5));
      const beam=g.createLinearGradient(0,0,455,0);beam.addColorStop(0,'#ffd993b8');beam.addColorStop(1,'#ffd99300');
      g.globalAlpha=.45+.5*flash;g.fillStyle=beam;g.beginPath();g.moveTo(0,-7);g.lineTo(455,-92);g.lineTo(455,64);g.lineTo(0,6);g.fill();g.restore();
      glow(g,794,491,44+flash*37,'#ffca69aa');
      for(let i=0;i<24;i++){
        const w=8+((i*31)%68),cx=x+Math.sin(i*19)*110+Math.sin(t*1.3+i)*15,cy=739+i*4;
        g.globalAlpha=(1-i/25)*(.28+.19*Math.sin(i+t*2.5));
        line(g,cx-w/2,cy,cx+w/2,cy,gold,2.7);
      }
      g.globalAlpha=1;
      [[95,365],[166,203],[761,284],[954,190],[1116,402],[1030,350],[111,598]].forEach(([a,b],i)=>star(g,a,b,8+5*Math.sin(1.9*t+i*4),i%2?gold:cream));
      g.save();g.translate(x,y+38*(1-ease(t/1.45)));
      circle(g,0,0,294,gold+'66',1.6);
      const peak=Math.max(...d.hours);
      d.hours.forEach((v,h)=>{
        const a=(h-6)*TAU/24,ca=Math.cos(a),sa=Math.sin(a),end=283+v/peak*29*ease((t-h*.045)/.85);
        line(g,ca*270,sa*270,ca*end,sa*end,v?gold:gold+'65',v?5:2);
      });
      g.rotate(.12+t*TAU/10);g.drawImage(disc,-280,-280);g.restore();
      [11,29,43,27,15,6].forEach((h,i)=>line(g,79+i*9,88-h/2,79+i*9,88+h/2,gold,5));
      text('StillLyrics',144,103,49,299,cream,'Georgia','italic');
      text(periodName(d.key)+'   /   '+types[d.kind],1124,100,36,636,cream,sans,600,'right');
      section(-.46,()=>{
        star(g,95,914,18,gold);
        text(story.tag,132,928,37,984,gold,sans,600);
        text(names?track.title:'一首歌，一段时间',71,1054,99,1058,cream,serif,700,'left',.61);
        text(names?track.artist:'已隐藏歌名与艺人',78,1134,48,660,gold,sans,500);
        text(art.duration(track.ms),1120,1134,39,365,mute,sans,500,'right');
      });
      line(g,78,1206,1122,1206,cream+'54');
      section(1.55,()=>{
        const w=text(story.metric,66,1426,198,437,gold,'Georgia',400);
        text(story.unit,84+w,1413,58,82,gold,serif,600);
        const a=Math.max(454,w+205);
        text(story.caption,a,1355,46,1128-a,cream,serif,600);
        const second=story.unit==='次'?'每个听过的日子，平均 '+(track.count/track.days).toFixed(2)+' 次':
          '这首歌听了 '+art.fmt(track.count)+' 次，分布在 '+track.days+' 天';
        text(second,a,1422,34,1128-a,mute);
      });
      section(3.4,()=>{
        const b=story.comparison;
        if(b){
          text('出现天数最多'+(b.ties>1?' · 并列之一':''),78,1550,35,590,tint,sans,600);
          text(art.fmt(b.count)+' 次   /   '+b.days+' 天',1122,1550,42,411,gold,sans,600,'right');
          text(names?b.title:'另一首歌',76,1638,56,1045,cream,serif,600);
          text(names?b.artist:'累计 '+art.duration(b.ms),78,1704,39,1000,mute);
        }else{
          text(story.legend,78,1570,40,742,cream,sans,500);
          text(story.stat,1124,1574,69,302,tint,'Georgia',500,'right');
          line(g,84,1636,1115,1636,cream+'38',16);
          const end=84+1031*story.bar*ease((t-3.45)/1.55);
          line(g,84,1636,end,1636,tint,16);circle(g,end,1636,14,cream);glow(g,end,1636,48,tint+'aa');
          text('共 '+art.fmt(d.songCount)+' 首歌   ·   '+art.fmt(d.days)+' 天有音乐',77,1721,35,663,mute);
          text(art.duration(d.totalMs),1122,1721,35,381,mute,sans,500,'right');
        }
      });
      section(4.7,()=>{
        line(g,78,1787,1122,1787,cream+'54');
        const foot=dates?musicStory.coverage(d):'依据本机记录   ·   '+(d.kind==='month'?d.days+' 天':d.activeMonths+' 个月')+'有记录'+(d.ongoing?'   ·   本期未结束':'');
        text(foot,78,1864,32,918,mute);
        star(g,1106,1853,16,gold);
      });
      g.restore();
    }
    return draw;
  }
  return {create,seconds};
})();
