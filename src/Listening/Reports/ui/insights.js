'use strict';
// Both the local explanation and the exported analysis use the same denominators.
const insights=(()=>{
  const {fmt,duration}=art;
  const short=iso=>iso.slice(5).replace('-','.');
  const span=row=>short(row.start)+' – '+short(row.end);
  const percent=(amount,total)=>(100*amount/total).toFixed(1)+'%';
  const avg=r=>r.totalMs/r.playCount;
  const prettyAverage=r=>duration(avg(r)<1000?Math.max(1,Math.round(avg(r))):Math.round(avg(r)/1000)*1000);
  const active=d=>d.months.filter(m=>m.days);
  function focus(d){
    const shared=d.activeMonths>=2;
    const count=shared?d.sharedSongs:d.repeatSongs;
    const ms=shared?d.sharedMs:d.repeatMs;
    const where=shared?'在有记录的 '+d.activeMonths+' 个月里，每个月都听过':'在不同的日子里听过';
    return {count,ms,where,shared,trackShare:percent(count,d.songCount),timeShare:percent(ms,d.totalMs)};
  }
  function relative(a,b){
    if(a===b)return '持平';
    const change=Math.abs((a-b)/b)*100;
    return (a>b?'增加':'减少')+(change<.05?'不到 0.1':change.toFixed(1))+'%';
  }
  function story(d){
    const f=focus(d),rows=[];
    rows.push(f.count?fmt(f.count)+' 首歌'+f.where+'。它们占曲目数的 '+f.trackShare+'，占听歌时长的 '+f.timeShare+'。':f.shared?'没有一首歌在每个有记录的月份都出现。':'这段时间还没有跨天重听的歌。');
    const p=d.topPlays,b=d.topDays;
    if(p.ties===1&&b.ties===1&&(p.title!==b.title||p.artist!==b.artist)){
      rows.push(p.artist+'《'+p.title+'》在 '+p.days+' 天里播放 '+fmt(p.count)+' 次。'+b.artist+'《'+b.title+'》的 '+fmt(b.count)+' 次播放分布在 '+b.days+' 天里。');
    }else if(p.ties===1){
      rows.push(p.artist+'《'+p.title+'》听了 '+fmt(p.count)+' 次，分布在 '+p.days+' 天。听这首歌的日子里，平均每天播放 '+(p.count/p.days).toFixed(1)+' 次。');
    }
    if(f.shared&&d.sharedTop){
      const s=d.sharedTop;
      rows.push('在这些跨月的歌里，'+s.artist+' 的《'+s.title+'》累计时长'+(s.ties>1?'并列':'')+'最长，共 '+duration(s.ms)+'。');
    }
    const night=d.hours.slice(0,6).reduce((a,b)=>a+b,0);
    rows.push('在零点至早上 6 点前结束的播放，累计 '+duration(night)+'，占总时长的 '+percent(night,d.totalMs)+'。');
    return rows;
  }
  const comparisonRows=(a,b)=>[
    ['听歌时长',duration(a.totalMs),duration(b.totalMs)],
    ['播放次数',fmt(a.playCount)+' 次',fmt(b.playCount)+' 次'],
    ['每次平均',prettyAverage(a),prettyAverage(b)],
    ['不同歌曲',fmt(a.songCount)+' 首',fmt(b.songCount)+' 首'],
    ['有记录的天数',a.days+' 天',b.days+' 天']
  ];
  function compare(box,d,element){
    const prev=d.previous;
    box.replaceChildren(element('h3','和上'+({month:'个月',year:'年',quarter:'季度'})[d.kind]+'比'));
    if(!prev){
      box.append(element('small','缺少对应日期的记录，暂不计算变化。'));return;
    }
    const {current:b,prior:a}=prev;
    const full=r=>r.start.replaceAll('-','.')+' – '+short(r.end);
    const table=element('table');
    [['统计区间',full(a),full(b)],...comparisonRows(a,b)].forEach((row,i)=>{
      const tr=element('tr');
      row.forEach(s=>tr.append(element(i?'td':'th',s)));table.append(tr);
    });
    const change=a.missingMonth||b.missingMonth?'比较范围内有整月缺少记录，未计算增幅。':
      '和上期相比，播放次数'+relative(b.playCount,a.playCount)+'，总时长'+relative(b.totalMs,a.totalMs)+'。';
    box.append(table,element('p',change+'两段时间都听过的有 '+fmt(prev.overlapSongs)+' 首歌、'+fmt(prev.overlapArtists)+' 位艺人。'),
      element('small','比较从两期第一天起相同天数的记录，排除未结束的今天。缺失日期可能影响比较。'));
  }

  function draw(d,names,p){
    const {g,c,book,sans,num,light,type,line,star,record,label,credit,range,chapter}=p;
    const f=focus(d),m=active(d);
    const ink=c.ink,accent=c.accent;
    function bar(x,y,w,h,ratio,bg,color){
      g.fillStyle=bg;g.fillRect(x,y,w,h);
      g.fillStyle=color;g.fillRect(x,y,w*ratio,h);
    }
    const term=f.shared?'每月都听的歌':'跨天重听的歌';
    type(term+'占了',73,226,46,book,light,600,'left',470);
    type(f.timeShare,65,411,175,num,c.highlight,400,'left',482);
    type('的听歌时间',76,493,47,book,light,600);
    const sentence=f.shared?'有记录的 '+d.activeMonths+' 个月里，'+fmt(f.count)+' 首歌每个月都听过':
        f.count?fmt(f.count)+' 首歌，在不止一天听过':'本期没有跨天重听的歌';
    type(sentence,74,604,36,sans,light,500,'left',1052);
    [['曲目占比',f.count,d.songCount,f.trackShare],['时长占比',f.ms,d.totalMs,f.timeShare]].forEach(([tag,n,total,s],i)=>{
      const y=667+i*68;
      type(tag,74,y+8,29,sans,light);
      bar(222,y-11,705,17,n/total,'#ffffff33',i?c.highlight:'#c9d7e8');
      type(s,1126,y+10,39,book,light,600,'right',175);
    });

    let closing='依据本机记录   ·   时长含首次播放';
    if(d.kind==='month'&&d.previous){
      const {prior:a,current:b}=d.previous;
      chapter('上月同期对比','取两个自然月前 '+Number(b.end.slice(8))+' 天');
      closing='两段时间都听过的歌有 '+fmt(d.previous.overlapSongs)+' 首';
      if((b.playCount-a.playCount)*(b.totalMs-a.totalMs)<0){
        closing='比上月同期'+(b.playCount<a.playCount?'少':'多')+'播 '+fmt(Math.abs(b.playCount-a.playCount))+' 次，时长'+(b.totalMs>a.totalMs?'多':'少')+'了 '+duration(Math.abs(b.totalMs-a.totalMs));
      }
      const rows=[['',span(a),span(b),'变化'],...comparisonRows(a,b).slice(0,4)];
      const changes=['',relative(b.totalMs,a.totalMs),relative(b.playCount,a.playCount),relative(avg(b),avg(a)),relative(b.songCount,a.songCount)];
      rows.forEach((row,i)=>{
        const y=991+i*82;
        type(row[0],74,y,32,sans,ink,500,'left',196);
        [1,2].forEach(col=>type(row[col],col===1?538:849,y,i?34:30,sans,ink,i?600:400,'right',280));
        type(i?changes[i]:row[3],1126,y,31,sans,accent,600,'right',244);
        if(!i)line(74,y+23,1126,y+23,ink+'4a',1.5);
      });
    }else if(d.kind==='year'&&m.length>1){
      const recent=m.slice(-4),high=Math.max(...recent.map(a=>a.ms/a.days));
      closing='跨天重听的 '+fmt(d.repeatSongs)+' 首歌，占时长的 '+percent(d.repeatMs,d.totalMs);
      chapter('每月的变化',names?'听歌日均  /  当月听得最久的艺人':'听歌日均  /  当月听过的歌');
      recent.forEach((a,i)=>{
        const y=969+(i+.5)*380/recent.length;
        type(a.month+' 月',74,y+9,35,book,ink,600,'left',100);
        bar(202,y-12,235,19,(a.ms/a.days)/high,ink+'22',accent);
        type(duration(Math.round(a.ms/a.days)),719,y+9,32,sans,ink,500,'right',248);
        const artist=names?(a.artistTies>1?'并列 · ':'')+a.topArtist:fmt(a.songCount)+' 首';
        type(label(artist,370,32),1126,y+9,32,sans,accent,600,'right',363);
      });
      if(m.length>4)type('最近 4 个有记录的月份',76,964,24,sans,ink);
    }else{
      const one=d.topPlays,two=d.topDays;
      const same=one.artist===two.artist&&one.title===two.title;
      if(same){
        chapter('一天里的音乐','按播放结束时间统计');
        const high=Math.max(...d.hours);
        d.hours.forEach((v,i)=>{
          const x=75+i*44, h=260*v/high;
          g.fillStyle=v===high?accent:ink;g.fillRect(x,1249-h,30,h);
          if(i%6===0||i===23)type(('0'+i).slice(-2)+' 时',x+15,1312,27,sans,ink,500,'center',95);
        });
      }else{
        chapter('两首歌，两种听法','只算听过这首歌的日子');
        if(f.shared)closing='这 '+fmt(f.count)+' 首歌，共听了 '+duration(f.ms);
        [one,two].forEach((t,i)=>{
          const y=1003+i*193;
          const caption=(i?'听过天数最多':'播放次数最多')+(t.ties>1?' · 并列之一':'');
          type(caption,74,y,30,sans,accent,600);
          type(fmt(t.count)+' 次    /    '+t.days+' 天',1126,y,34,sans,ink,600,'right',440);
          const name=names?credit(t,1045,40):'累计 '+duration(t.ms);
          type(label(name,1045,40),74,y+60,40,sans,ink,600,'left',1048);
          const rate=t.count/t.days;
          bar(74,y+98,736,15,rate/Math.max(one.count/one.days,two.count/two.days),ink+'22',accent);
          type('日均 '+rate.toFixed(1)+' 次',1126,y+117,31,sans,accent,600,'right',290);
        });
      }
    }

    line(74,1391,1126,1391,ink+'40');
    if(d.kind==='month'&&d.previous?.groups){
      const {common,returning,newHere}=d.previous.groups;
      const days=Number(d.previous.current.end.slice(8));
      type('本月前 '+days+' 天',74,1465,39,book,ink,700);
      type('曲数  /  时长占比'+(names?'  /  组内时长第一':'  /  累计时长'),1126,1465,30,sans,accent,500,'right');
      [['两期都听过',common],['此前听过¹',returning],['记录中初见',newHere]].forEach(([title,group],i)=>{
        const y=1536+74*i, t=group.top;
        type(title,74,y,33,sans,ink,600);
        type(fmt(group.songCount)+' 首',405,y,32,sans,ink,500,'right',136);
        type(percent(group.totalMs,d.previous.current.totalMs),570,y,33,sans,accent,600,'right',147);
        const value=!t?'—':names?(t.ties>1?'并列 · ':'')+credit(t,t.ties>1?430:518,31):duration(group.totalMs);
        type(value,1126,y,31,sans,ink,600,'right',518);
      });
      type('¹ 此前有记录，但上月同期未出现。首次出现只针对本机记录。',74,1742,26,sans,ink);
    }else{
      record();
      const t=d.topTime;
      type('累计听得最久的歌'+(t.ties>1?' · 并列之一':''),421,1473,30,sans,accent,600);
      type(names?label(t.title,712,42):'单曲总时长',421,1545,46,book,ink,700,'left',704);
      type(names?label(t.artist,685,31):'占本期时长 '+percent(t.ms,d.totalMs),421,1605,31,sans,ink,500,'left',685);
      type(duration(t.ms)+'   ·   '+fmt(t.count)+' 次   ·   '+t.days+' 天',421,1696,37,sans,ink,600,'left',703);
    }
    line(74,1772,1126,1772,ink+'40');
    star(92,1839,17,accent);
    type(range(d),131,1851,29,sans,ink,500,'left',375);
    type(closing,1126,1851,30,sans,accent,600,'right',583);
  }
  return {draw,compare,story};
})();
