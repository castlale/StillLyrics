'use strict';
// Text, poster and video are derived from the same immutable period. Only the
// personal selection changes here, never the rankings or their denominators.
const musicStory=(()=>{
  const {duration,fmt}=art;
  const pct=(n,d)=>(100*n/d).toFixed(1)+'%';
  const tied=t=>t.ties>1?' · '+fmt(t.ties)+' 首并列之一':'';
  const name=t=>t.artist+'《'+t.title+'》';
  const same=(x,y)=>x.artist===y.artist&&x.title===y.title;
  const short=s=>s.slice(5).replace('-','.');
  function coverage(d){
    const from=short(d.first),to=short(d.last);
    return (from===to?from:from+' — '+to)+' 有记录'+(d.ongoing?'   ·   截至 '+short(d.end):'')+
      (d.kind==='year'?'   ·   共 '+d.activeMonths+' 个月':'');
  }
  function defaultPick(d){
    if(d.kind==='year'&&d.sharedTop)return d.sharedTop;
    if(d.kind==='month'&&d.artistTrack&&d.artistTrack.ms>=.25*d.topArtist.ms)return d.artistTrack;
    return d.topPlays;
  }
  function make(d,key){
    const pick=key==='again'?d.reunion:key?d.choices[Number(key)]:null;
    const track=pick||defaultPick(d);
    const other=!same(track,d.topDays)?d.topDays:null;
    let tag='播放次数最多'+tied(track),metric=fmt(track.count),unit='次',caption='分布在 '+track.days+' 个有记录的日子里';
    let detail='这首歌一共听了 '+duration(track.ms)+'，占本期时长的 '+pct(track.ms,d.totalMs)+'。';
    let comparison=null,bar=track.ms/d.totalMs,legend='这首歌占全部听歌时间',stat=pct(track.ms,d.totalMs);
    if(key==='again'&&pick){
      tag='又听见这首歌';metric=fmt(track.gapDays);unit='天';caption='两次记录之间的间隔';
      detail='上一次记录在 '+short(track.previousDate)+'，'+short(track.firstDate)+' 又听到它。这个月已有 '+track.count+' 次，分布在 '+track.days+' 天。';
    }else if(pick){
      tag='我选的代表曲';
    }else if(d.kind==='year'&&d.sharedTop){
      tag='每月都听的歌中，累计时长最长'+tied(track);
      metric=fmt(d.sharedSongs);unit='首';caption='在有记录的 '+d.activeMonths+' 个月里，月月都在';
      bar=d.sharedMs/d.totalMs;legend='这些歌占全部听歌时间';stat=pct(d.sharedMs,d.totalMs);
      detail=fmt(d.sharedSongs)+' 首歌在有记录的 '+d.activeMonths+' 个月里月月出现。它们只占曲目的 '+pct(d.sharedSongs,d.songCount)+'，却占了 '+stat+' 的听歌时间。';
      if(d.sharedSongs===d.songCount||d.sharedMs/d.totalMs<=d.sharedSongs/d.songCount)
        detail=fmt(d.sharedSongs)+' 首歌在有记录的 '+d.activeMonths+' 个月里月月出现，占本期曲目的 '+pct(d.sharedSongs,d.songCount)+'，占听歌时长的 '+stat+'。';
    }else if(d.kind==='quarter'&&other&&track.days<other.days){
      caption='集中在 '+track.days+' 天里';
      comparison=other;
      detail=name(other)+' 听了 '+fmt(other.count)+' 次，分布在 '+other.days+' 天，出现天数'+(other.ties>1?'并列':'')+'最多。';
    }else if(d.kind==='month'&&track.artist===d.topArtist.artist&&d.topArtist.ties===1){
      if(track===d.artistTrack)tag='本月艺人榜首 · 听得最久的一首'+tied(track);
      bar=track.ms/d.topArtist.ms;stat=pct(track.ms,d.topArtist.ms);legend='听这位艺人的时间，这首歌占了';
      detail='这个月听 '+track.artist+' 的 '+duration(d.topArtist.ms)+' 里，有 '+stat+' 给了这首歌。';
    }
    return {track,tag,metric,unit,caption,comparison,bar,legend,stat,detail};
  }
  function findings(d,box,el){
    const add=(title,text)=>{box.append(el('h3',title),el('p',text))};
    box.replaceChildren();
    const v=d.previous;
    if(d.kind==='month'&&v?.groups){
      const {common,returning,newHere,priorCommonMs}=v.groups;
      const a=v.prior,b=v.current;
      const n=Number(b.end.slice(8));
      const diff=b.totalMs-a.totalMs;
      add('两个月的前 '+n+' 天','本月比上月同期'+(!diff?'时长相同':(diff>0?'多听了 ':'少听了 ')+duration(Math.abs(diff)))+'。'+
        '两期都出现的 '+fmt(common.songCount)+' 首歌，时长占比从 '+pct(priorCommonMs,a.totalMs)+' 变为 '+pct(common.totalMs,b.totalMs)+'。');
      for(const [title,g] of [['两期都听过',common],['此前听过，上月同期未出现',returning],['记录中首次出现',newHere]]){
        const line=el('div');line.className='group';
        line.append(el('span',title),el('b',fmt(g.songCount)+' 首 · '+pct(g.totalMs,b.totalMs)));
        if(g.top)line.append(el('small','时长'+(g.top.ties>1?'并列':'')+'第一　'+name(g.top)+' · '+duration(g.top.ms)));
        box.append(line);
      }
      box.append(el('small','占比按本月前 '+n+' 天的听歌时长计算。首次出现只针对本机已有记录。'));
      const n1=b.playCount-a.playCount,n2=b.over30Count-a.over30Count;
      const delta=x=>x?(x>0?'增加 ':'减少 ')+fmt(Math.abs(x))+' 次':'持平';
      add(n1*n2<0?'短记录改变了次数趋势':'短记录有多少影响？','按全部记录，播放'+delta(n1)+'。只看超过 30 秒的记录，次数'+delta(n2)+'，时长从 '+duration(a.over30Ms)+' 变为 '+duration(b.over30Ms)+'。短记录不一定是切歌。');
    }
    if(d.reunion){
      const t=d.reunion;
      add('隔了 '+fmt(t.gapDays)+' 天，又听见',name(t)+' 从 '+t.previousDate.replaceAll('-','.')+' 到 '+short(t.firstDate)+' 再次出现。本月听了 '+fmt(t.count)+' 次，分布在 '+t.days+' 天。');
    }
    if(d.kind==='quarter'){
      for(const [title,t] of [['循环次数最多',d.topPlays],['出现天数最多',d.topDays]]){
        if(t===d.topDays&&same(t,d.topPlays))continue;
        add(title+tied(t),name(t));
        box.append(el('small',d.months.map((m,i)=>m.month+' 月 '+(m.days?fmt(t.monthlyCounts[i])+' 次':'无记录')).join('　/　')));
      }
    }
    if(d.kind==='year'){
      const ms=d.months.filter(m=>m.days);
      add('每月听得最久的艺人',ms.map(m=>m.month+' 月 '+m.topArtist+(m.artistTies>1?'（并列）':'')).join('　/　'));
      if(d.activeMonths>=2&&!d.sharedSongs)box.append(el('p','没有一首歌在每个有记录的月份都出现。'));
    }
  }
  return {coverage,make,findings,name};
})();
