{
/* ---------- utilities ---------- */
const D=document,$=(s,r=D)=>r.querySelector(s),$$=(s,r=D)=>[...r.querySelectorAll(s)];
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const ic=(n,c='')=>`<svg class="i ${c}" aria-hidden="true"><use href="#i-${n}"/></svg>`;
const fmt=n=>Math.round(n).toLocaleString('en-US');
const kf=n=>n>=10000?Math.round(n/1000)+'K':n>=1000?(n/1000).toFixed(1).replace(/\.0$/,'')+'K':String(Math.round(n));
const pct=(a,b)=>b?Math.round((a-b)/b*100):0;
const DAYS=['Sun','Mon','Tue','Wed','Thu','Fri','Sat'],DAYL=['Sunday','Monday','Tuesday','Wednesday','Thursday','Friday','Saturday'];
const MON=['Jan','Feb','Mar','Apr','May','Jun','Jul','Aug','Sep','Oct','Nov','Dec'],MONL=['January','February','March','April','May','June','July','August','September','October','November','December'];
const NOW=new Date(2026,10,28,14,50);
const p2=n=>String(n).padStart(2,'0');
const ft=d=>p2(d.getHours())+':'+p2(d.getMinutes());
const fd=d=>`${DAYS[d.getDay()]} ${d.getDate()} ${MON[d.getMonth()]}`;
const sameDay=(a,b)=>a.getFullYear()==b.getFullYear()&&a.getMonth()==b.getMonth()&&a.getDate()==b.getDate();
const rel=d=>{const t=new Date(NOW);t.setHours(0,0,0,0);const x=new Date(d);x.setHours(0,0,0,0);const n=Math.round((x-t)/864e5);return n==0?'Today':n==1?'Tomorrow':n==-1?'Yesterday':n<-1&&n>-7?n*-1+' days ago':fd(d)};
const ago=d=>{const m=Math.round((NOW-d)/6e4);return m<60?m+'m ago':m<1440?Math.round(m/60)+'h ago':Math.round(m/1440)+'d ago'};
const until=d=>{const m=Math.round((d-NOW)/6e4);const h=Math.floor(m/60);return h>=24?Math.floor(h/24)+'d '+(h%24)+'h':h+'h '+(m%60)+'m'};
const durf=m=>Math.floor(m/60)+'h'+(m%60?' '+(m%60)+'m':'');
const isoD=d=>d.getFullYear()+'-'+p2(d.getMonth()+1)+'-'+p2(d.getDate());
let uid=0;
const hue=s=>{let h=0;for(const c of s)h=(h*31+c.charCodeAt(0))%360;return h};
const av=(n,c='')=>{const h=hue(n);return `<span class="av ${c}" style="background:linear-gradient(135deg,hsl(${h} 65% 55%),hsl(${(h+40)%360} 70% 38%))">${esc(n.replace(/[^A-Za-z0-9]/g,'').slice(0,1).toUpperCase())}</span>`};

/* ---------- games & generated art ---------- */
const G={
 'It Takes Two':{c:['#ff6b9a','#5b21b6'],m:'heart'},
 'Lethal Company':{c:['#fb923c','#2a1205'],m:'tri'},
 'Valorant':{c:['#ff4d5e','#1a1430'],m:'shard'},
 'Phasmophobia':{c:['#2dd4bf','#071423'],m:'moon'},
 'Minecraft':{c:['#4ade80','#0f3b2a'],m:'block'},
 'Helldivers 2':{c:['#fbbf24','#17130c'],m:'star'},
 "Baldur's Gate 3":{c:['#c084fc','#160b2e'],m:'dice'},
 'Just Chatting':{c:['#a78bfa','#141238'],m:'bubble'},
 'Jackbox Party Pack':{c:['#f472b6','#25205e'],m:'ring'},
 'Rocket League':{c:['#38bdf8','#0b1740'],m:'ring'},
 'Variety':{c:['#8b5cf6','#0c4a6e'],m:'bubble'}
};
const GAMES=Object.keys(G).filter(g=>g!='Variety');
const shape=(m,x,y,z,o,r)=>{const t=`transform="translate(${x.toFixed(1)} ${y.toFixed(1)}) rotate(${r.toFixed(0)}) scale(${z.toFixed(1)})" opacity="${o}"`;
 switch(m){
  case'heart':return `<path ${t} d="M0 .35C-.15.2-.55-.05-.55-.32-.55-.52-.4-.65-.25-.65-.12-.65-.03-.57 0-.48.03-.57.12-.65.25-.65.4-.65.55-.52.55-.32.55-.05.15.2 0 .35z"/>`;
  case'tri':return `<polygon ${t} points="0,-.6 .52,.3 -.52,.3"/>`;
  case'shard':return `<polygon ${t} points="0,-.7 .18,0 0,.7 -.1,0"/>`;
  case'moon':return `<path ${t} d="M.2-.5A.5.5 0 1 0 .2.5.4.4 0 1 1 .2-.5z"/>`;
  case'block':return `<rect ${t.replace(/rotate\(\d+\)/,'rotate(0)')} x="-.35" y="-.35" width=".7" height=".7" rx=".04"/>`;
  case'star':return `<polygon ${t} points="0,-.5 .12,-.16 .48,-.15 .19,.06 .29,.4 0,.2 -.29,.4 -.19,.06 -.48,-.15 -.12,-.16"/>`;
  case'dice':return `<g ${t}><rect x="-.35" y="-.35" width=".7" height=".7" rx=".14"/></g>`;
  case'bubble':return `<path ${t} d="M-.45-.3h.9a.1.1 0 0 1 .1.1v.4a.1.1 0 0 1-.1.1H-.1L-.3.5V.3h-.15a.1.1 0 0 1-.1-.1v-.4a.1.1 0 0 1 .1-.1z"/>`;
  default:return `<circle ${t} r=".4" fill="none" stroke="#fff" stroke-width=".1"/>`;
 }};
const art=(g,n=1)=>{const a=G[g]||G.Variety;let s=(n*9301+g.length*49297)%2147483646+1;const r=()=>(s=s*16807%2147483647)/2147483647;const id='a'+(uid++);let sh='';
 for(let i=0;i<9;i++)sh+=shape(a.m,r()*320,r()*180,24+r()*80,(.06+r()*.2).toFixed(2),r()*360);
 const hx=190+r()*80,hy=70+r()*30;
 return `<svg viewBox="0 0 320 180" preserveAspectRatio="xMidYMid slice" aria-hidden="true"><defs><linearGradient id="${id}" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${a.c[0]}"/><stop offset="1" stop-color="${a.c[1]}"/></linearGradient><radialGradient id="${id}r" cx=".78" cy=".15" r=".75"><stop offset="0" stop-color="#fff" stop-opacity=".38"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient></defs><rect width="320" height="180" fill="url(#${id})"/><rect width="320" height="180" fill="url(#${id}r)"/><g fill="#fff">${sh}</g><g fill="#000" opacity=".22">${shape(a.m,hx+8,hy+10,120,1,-8)}</g><g fill="#fff" opacity=".9">${shape(a.m,hx,hy,120,1,-8)}</g><rect y="80" width="320" height="100" fill="url(#shade)"/></svg>`};

/* ---------- sample data ---------- */
const at=(m,d,h=0,mi=0)=>new Date(2026,m,d,h,mi);
let streams=[
 {id:'s1',t:'It Takes Two finale: we will (probably) not break up',g:'It Takes Two',d:at(10,28,20),dur:180,st:'scheduled',desc:'The final chapter. Chat picks a punishment for every fail and we finally settle who the better half is. Giveaway at 500 viewers.',tags:['Co-op','Couples','English','Chat decides']},
 {id:'s2',t:'Lethal Company with chat: quota or bust',g:'Lethal Company',d:at(10,29,19,30),dur:210,st:'scheduled',desc:'Viewer crew joins from the Discord queue. Proximity chat on, sanity off.',tags:['Viewer games','Horror','English']},
 {id:'s3',t:'Valorant ranked grind: road to Diamond',g:'Valorant',d:at(11,1,20),dur:180,st:'scheduled',desc:'Duo queue. Every loss = one squat. Every ace = one sub giveaway.',tags:['Competitive','FPS','Dutch']},
 {id:'s4',t:'Phasmophobia nightmare mode with subs',g:'Phasmophobia',d:at(11,3,20),dur:180,st:'draft',desc:'Two sub slots per contract. Still deciding on the custom difficulty.',tags:['Horror','Viewer games']},
 {id:'s5',t:'Sinterklaas special: gifts, games & giveaways',g:'Just Chatting',d:at(11,5,19),dur:240,st:'scheduled',desc:'Pakjesavond on stream. Gift-a-sub surprise wheel, poems from chat, and a chocolate letter tier list.',tags:['Special','Giveaway','Dutch','Family friendly']},
 {id:'s6',t:'Minecraft Clubhouse: winter village build night',g:'Minecraft',d:at(11,6,19,30),dur:180,st:'scheduled',desc:'Community server build night. Best house wins a custom Discord role.',tags:['Community','Chill','Building']},
 {id:'s7',t:'Helldivers 2: spreading managed democracy (badly)',g:'Helldivers 2',d:at(11,8,20),dur:180,st:'scheduled',desc:'Four-player squads with friends of the channel.',tags:['Co-op','Shooter','English']},
 {id:'s8',t:"Baldur's Gate 3 couples run: act 2",g:"Baldur's Gate 3",d:at(11,10,20),dur:240,st:'draft',desc:'Split-screen co-op. Chat controls every dialogue roll above DC 15.',tags:['RPG','Co-op','Chat decides']},
 {id:'s9',t:'Community game night: Jackbox',g:'Jackbox Party Pack',d:at(11,12,20),dur:180,st:'scheduled',desc:'Audience mode on. Discord members get first room codes.',tags:['Community','Party','English']},
 {id:'s10',t:'12-hour winter marathon',g:'Variety',d:at(11,19,10),dur:720,st:'scheduled',desc:'A full day of games picked by channel point votes. Schedule posted in #announcements one week before.',tags:['Marathon','Special','Variety']},
 {id:'p1',t:'Nightmare difficulty, no flashlights',g:'Phasmophobia',d:at(10,26,20),dur:195,st:'ended',avg:212,peak:388,fol:41,chat:4210},
 {id:'p2',t:'Ranked with the Clubhouse',g:'Valorant',d:at(10,24,20),dur:170,st:'ended',avg:168,peak:290,fol:22,chat:2980},
 {id:'p3',t:'Quota or divorce',g:'Lethal Company',d:at(10,22,19,30),dur:230,st:'ended',avg:241,peak:402,fol:64,chat:6120},
 {id:'p4',t:'Chapter 5: the snow globe',g:'It Takes Two',d:at(10,21,20),dur:185,st:'ended',avg:198,peak:331,fol:38,chat:3870},
 {id:'p5',t:'Clubhouse server: wedding chapel build',g:'Minecraft',d:at(10,19,20),dur:200,st:'ended',avg:176,peak:262,fol:27,chat:2650},
 {id:'p6',t:'Duo queue until we fight',g:'Valorant',d:at(10,17,20),dur:160,st:'ended',avg:152,peak:240,fol:18,chat:2210},
 {id:'p7',t:'Democracy, now with friends',g:'Helldivers 2',d:at(10,15,19,30),dur:210,st:'ended',avg:189,peak:317,fol:33,chat:3340},
 {id:'p8',t:'Wedding planning Q&A',g:'Just Chatting',d:at(10,14,20),dur:150,st:'ended',avg:226,peak:371,fol:52,chat:5560},
 {id:'p9',t:'Ghost hunting with subs',g:'Phasmophobia',d:at(10,12,20),dur:180,st:'ended',avg:171,peak:284,fol:25,chat:2890},
 {id:'p10',t:'Valorant ranked',g:'Valorant',d:at(10,10,20),dur:180,st:'cancelled',desc:'Cancelled: both down with the flu.'},
 {id:'p11',t:'Lethal Company: employee of the month',g:'Lethal Company',d:at(10,8,19,30),dur:220,st:'ended',avg:205,peak:356,fol:44,chat:4410},
 {id:'p12',t:'Chapter 4: the clock tower',g:'It Takes Two',d:at(10,7,20),dur:175,st:'ended',avg:183,peak:298,fol:31,chat:3120}
];
// earlier history, generated for analytics
const hist=[];{let s=42;const r=()=>(s=s*16807%2147483647)/2147483647;const titles=['night with chat','chaos','grind','squad up','late night run','viewer games','chill stream','first time playing'];
 for(let d=new Date(2025,10,9);d<at(10,7,0);d.setDate(d.getDate()+1)){const w=d.getDay();if(![0,2,4,6].includes(w)||r()<.12)continue;const t=(d-new Date(2025,10,9))/(at(10,7)-new Date(2025,10,9));const g=GAMES[Math.floor(r()*GAMES.length)];const base=78+t*102+(w==6?14:w==0?10:0);const avg=Math.round(base*(.82+r()*.36));
  hist.push({id:'h'+hist.length,t:g+' '+titles[Math.floor(r()*titles.length)],g,d:new Date(d.getFullYear(),d.getMonth(),d.getDate(),w==0?19:20,w==0?30:0),dur:Math.round(140+r()*100),st:'ended',avg,peak:Math.round(avg*(1.45+r()*.4)),fol:Math.round(avg*(.1+r()*.1)),chat:Math.round(avg*(12+r()*10))})}}
const ended=()=>[...hist,...streams.filter(s=>s.st=='ended')].sort((a,b)=>a.d-b.d);
const upcoming=()=>streams.filter(s=>s.d>NOW&&s.st!='cancelled'&&s.st!='ended').sort((a,b)=>a.d-b.d);

let clips=[
 {id:'c1',t:'Tijme falls off the same ledge four times in a row',g:'It Takes Two',ty:'clip',by:'pixelpanda_',d:at(10,21,21,14),len:'0:28',v:18420,l:1260,st:'published'},
 {id:'c2',t:'The scream that woke the neighbours',g:'Phasmophobia',ty:'clip',by:'NachtUil',d:at(10,26,21,40),len:'0:19',v:12980,l:1104,st:'published'},
 {id:'c3',t:'Jester pops, everyone dies, nobody learns',g:'Lethal Company',ty:'clip',by:'GG_Wessel',d:at(10,22,22,5),len:'0:42',v:9870,l:842,st:'published'},
 {id:'c4',t:'1v4 clutch on Ascent (then thrown next round)',g:'Valorant',ty:'clip',by:'Dutchie_Dex',d:at(10,24,21,2),len:'0:35',v:6240,l:511,st:'published'},
 {id:'c5',t:'Full highlight: Quota or divorce',g:'Lethal Company',ty:'highlight',by:'TroubleCouple',d:at(10,23,11),len:'14:52',v:3410,l:388,st:'published'},
 {id:'c6',t:'Who left the van door open?!',g:'Phasmophobia',ty:'clip',by:'LunaByte',d:at(10,26,22,31),len:'0:24',v:2870,l:260,st:'processing'},
 {id:'c7',t:'Creeper ruins the wedding chapel',g:'Minecraft',ty:'clip',by:'mossyknight',d:at(10,19,21,48),len:'0:31',v:8130,l:930,st:'published'},
 {id:'c8',t:'Highlight: snow globe chapter, best moments',g:'It Takes Two',ty:'highlight',by:'TroubleCouple',d:at(10,22,10),len:'18:07',v:2950,l:301,st:'published'},
 {id:'c9',t:'Wedding planning Q&A: the proposal story',g:'Just Chatting',ty:'highlight',by:'TroubleCouple',d:at(10,15,12),len:'22:40',v:5620,l:812,st:'published'},
 {id:'c10',t:'Democracy has been spread (onto each other)',g:'Helldivers 2',ty:'clip',by:'kaasbaas',d:at(10,15,21,12),len:'0:38',v:7410,l:688,st:'published'},
 {id:'c11',t:'Chat votes us into the worst possible ending',g:"Baldur's Gate 3",ty:'clip',by:'ravenclaw88',d:at(10,3,22,10),len:'0:51',v:4380,l:402,st:'archived'},
 {id:'c12',t:'Rank-up moment: Platinum 3!',g:'Valorant',ty:'clip',by:'zoe_plays',d:at(10,17,22,4),len:'0:22',v:3990,l:455,st:'published'},
 {id:'c13',t:'Highlight: nightmare difficulty, no flashlights',g:'Phasmophobia',ty:'highlight',by:'TroubleCouple',d:at(10,27,10),len:'16:21',v:0,l:0,st:'draft'},
 {id:'c14',t:'Loot goblin speedrun to the ship',g:'Lethal Company',ty:'clip',by:'frikandelfanaat',d:at(10,8,21,30),len:'0:33',v:6650,l:597,st:'published'},
 {id:'c15',t:'"I can fix him" (she could not fix him)',g:'It Takes Two',ty:'clip',by:'NachtUil',d:at(10,7,21,20),len:'0:17',v:11240,l:1390,st:'published'},
 {id:'c16',t:'Duo queue argument, fully subtitled',g:'Valorant',ty:'clip',by:'pixelpanda_',d:at(10,24,22,40),len:'0:46',v:1780,l:221,st:'processing'}
];
const members=[
 {n:'NachtUil',role:'mod',since:'Mar 2024',hrs:412,msgs:18420,last:'Online',st:'on',subm:20},
 {n:'pixelpanda_',role:'mod',since:'Jun 2024',hrs:356,msgs:14210,last:'Online',st:'on',subm:16},
 {n:'GG_Wessel',role:'vip',since:'Jan 2025',hrs:248,msgs:9310,last:'2h ago',st:'idle',subm:11},
 {n:'LunaByte',role:'sub',since:'Feb 2025',hrs:221,msgs:7820,last:'Online',st:'on',subm:9},
 {n:'Dutchie_Dex',role:'sub',since:'Apr 2025',hrs:187,msgs:6140,last:'5h ago',st:'',subm:7},
 {n:'mossyknight',role:'vip',since:'Sep 2024',hrs:176,msgs:5530,last:'Yesterday',st:'',subm:14},
 {n:'kaasbaas',role:'sub',since:'May 2025',hrs:149,msgs:4920,last:'Online',st:'on',subm:6},
 {n:'frikandelfanaat',role:'sub',since:'Jul 2025',hrs:132,msgs:4410,last:'3d ago',st:'',subm:4},
 {n:'ravenclaw88',role:'follower',since:'Aug 2025',hrs:98,msgs:2210,last:'Online',st:'on',subm:0},
 {n:'zoe_plays',role:'sub',since:'Oct 2025',hrs:91,msgs:3120,last:'1h ago',st:'idle',subm:2},
 {n:'BramBraadworst',role:'follower',since:'Nov 2026',hrs:6,msgs:84,last:'Online',st:'on',subm:0},
 {n:'sunny_sleepz',role:'follower',since:'Nov 2026',hrs:4,msgs:31,last:'Yesterday',st:'',subm:0},
 {n:'toxic_tony99',role:'banned',since:'Oct 2026',hrs:2,msgs:57,last:'Banned 12 Nov',st:'',subm:0}
];
let sessions=[
 {id:'g1',g:'Lethal Company',t:'Viewer crew #12: after-stream run',d:at(10,28,23,15),plat:'PC',max:4,p:['NachtUil','LunaByte'],host:'Tijme',voice:'Squad 1',who:'Subscribers',desc:'Quick three-moon run after tonight\'s stream. Proximity chat, no backseating.'},
 {id:'g2',g:'Minecraft',t:'Clubhouse server: winter village',d:at(10,29,15),plat:'Cross-play',max:20,p:['mossyknight','kaasbaas','GG_Wessel','zoe_plays','frikandelfanaat','pixelpanda_','ravenclaw88','LunaByte','Dutchie_Dex','BramBraadworst','sunny_sleepz','NachtUil','Tijme','Co-host'],host:'Co-host',voice:'Lobby',who:'Discord members',desc:'Build the winter village around spawn. Bring spruce. Lots of spruce.'},
 {id:'g3',g:'Valorant',t:'5v5 customs: Clubhouse vs Mods',d:at(11,2,20,30),plat:'PC',max:10,p:['NachtUil','pixelpanda_','GG_Wessel','LunaByte','Dutchie_Dex','kaasbaas','zoe_plays','mossyknight','Tijme','Co-host'],wait:['ravenclaw88','frikandelfanaat'],host:'Tijme',voice:'Squad 1',who:'Everyone',desc:'Two teams, best of three on Ascent, Lotus and Sunset. Streamed on Twitch.'},
 {id:'g4',g:'Phasmophobia',t:'Ghost hunt with subs',d:at(11,4,21),plat:'PC',max:4,p:['Co-host','zoe_plays'],host:'Co-host',voice:'Squad 2',who:'Subscribers',desc:'Professional difficulty, no evidence chat. Cursed possession roulette.'},
 {id:'g5',g:'Rocket League',t:'2v2 winter cup',d:at(11,6,14),plat:'Cross-play',max:16,p:['GG_Wessel','Dutchie_Dex','kaasbaas','ravenclaw88','pixelpanda_','mossyknight','frikandelfanaat','LunaByte','BramBraadworst','NachtUil','sunny_sleepz'],host:'Tijme',voice:'Stream stage',who:'Everyone',desc:'Single elimination bracket, winners get the Winter Champ role and a sub gift.'},
 {id:'g6',g:'Jackbox Party Pack',t:'Quiplash night',d:at(11,11,20),plat:'Browser',max:8,p:['LunaByte','zoe_plays','NachtUil'],host:'Co-host',voice:'Lobby',who:'Discord members',desc:'Party Pack 10. Audience mode for everyone else.'}
];
const pastSessions=[
 {g:'Helldivers 2',t:'Operation: Snowball',d:at(10,22,15),n:4,max:4,res:'3 of 4 missions cleared',mvp:'kaasbaas'},
 {g:'Minecraft',t:'Build contest: wedding chapel',d:at(10,15,15),n:17,max:20,res:'Winner: mossyknight',mvp:'mossyknight'},
 {g:'Valorant',t:'Customs: couples vs chat',d:at(10,11,20,30),n:10,max:10,res:'Couples won 2-1',mvp:'Dutchie_Dex'},
 {g:'Lethal Company',t:'Viewer crew #11',d:at(10,8,23),n:4,max:4,res:'Quota met 4 times',mvp:'NachtUil'},
 {g:'Jackbox Party Pack',t:'Halloween Jackbox',d:at(9,31,20),n:8,max:8,res:'Winner: LunaByte',mvp:'LunaByte'}
];
const events=[
 {d:at(10,29,15),t:'Minecraft winter village build',k:'Gaming session',ic:'pad'},
 {d:at(11,2,20,30),t:'5v5 customs: Clubhouse vs Mods',k:'Gaming session',ic:'pad'},
 {d:at(11,5,19),t:'Sinterklaas special + giveaway',k:'Stream event',ic:'gift'},
 {d:at(11,9,21),t:'Discord movie night: Home Alone',k:'Discord event',ic:'discord'},
 {d:at(11,19,10),t:'12-hour winter marathon',k:'Stream event',ic:'radio'}
];
const activity=[
 {ic:'heart',c:'#ff6b9a',t:'<b>BramBraadworst</b> followed',w:at(10,28,13,58)},
 {ic:'star',c:'#f0abfc',t:'<b>LunaByte</b> resubscribed for 9 months',w:at(10,28,12,40)},
 {ic:'gift',c:'#a78bfa',t:'<b>GG_Wessel</b> gifted 5 subs to the community',w:at(10,27,22,10)},
 {ic:'zap',c:'#38bdf8',t:'<b>hollandse_hendrik</b> raided with 84 viewers',w:at(10,26,22,52)},
 {ic:'heart',c:'#ff6b9a',t:'<b>sunny_sleepz</b> followed',w:at(10,26,21,30)},
 {ic:'discord',c:'#8c96ff',t:'<b>frikandelfanaat</b> joined the Discord',w:at(10,26,18,4)}
];
const notifs=[
 {ic:'scissors',t:'<b>pixelpanda_</b> created a clip: "Duo queue argument, fully subtitled"',w:at(10,28,13,20),u:1},
 {ic:'shield',t:'AutoMod held <b>3 messages</b> in #general for review',w:at(10,28,12,5),u:1},
 {ic:'pad',t:'<b>LunaByte</b> joined Lethal Company viewer crew #12',w:at(10,28,11,48),u:1},
 {ic:'warn',t:'StreamElements token expired. Reconnect to keep alerts running.',w:at(10,27,9,0),u:0},
 {ic:'trend',t:'Quota or divorce is your best stream this month (241 avg viewers)',w:at(10,23,10,0),u:0}
];
const channels=[
 {cat:'Info',ch:[['welcome',120,4],['announcements',86,12],['rules',0,1],['stream-schedule',14,6]]},
 {cat:'Community',ch:[['general',1932,100],['clips',241,38],['memes',612,64],['game-night',388,48],['pets',97,18]]},
 {cat:'Voice',v:1,ch:[['Lobby',7,40],['Squad 1',4,26],['Squad 2',0,0],['Stream stage',0,8]]}
];
const roles=[
 {n:'Streamers',c:'#a78bfa',k:2,a:false},{n:'Moderators',c:'#38bdf8',k:7,a:false},{n:'VIP',c:'#f472b6',k:18,a:false},{n:'Twitch Subscriber',c:'#c084fc',k:146,a:true,sync:1},{n:'Stream Pings',c:'#fbbf24',k:1204,a:true},{n:'Clubhouse Regular',c:'#4ade80',k:322,a:true},{n:'Winter Champ',c:'#7dd3fc',k:0,a:false}
];
const dmsgs=[
 {n:'NachtUil',ch:'general',t:'reminder: It Takes Two finale tonight at 20:00, chat punishments list is pinned',w:at(10,28,13,41)},
 {n:'TC Bot',bot:1,ch:'clips',t:'New clip by pixelpanda_: Duo queue argument, fully subtitled',w:at(10,28,13,20)},
 {n:'kaasbaas',ch:'game-night',t:'who is up for the minecraft build tomorrow? I have 2 stacks of spruce',w:at(10,28,12,58)},
 {n:'LunaByte',ch:'general',t:'9 months!! thank you for the emote unlock 💜',w:at(10,28,12,41)},
 {n:'mossyknight',ch:'memes',t:'posted an image',w:at(10,28,11,9)}
];

/* ---------- state ---------- */
const S={page:'overview',collapsed:false,cal:{y:2026,m:10},sel:'s1',cf:{q:'',ty:'all',g:'all',st:'all',sort:'new',view:'grid'},mf:{q:'',role:'all'},stab:'upcoming',range:'30d',mtab:'cal',setTab:'profile',integ:{twitch:'connected',discord:'connected',youtube:'disconnected',streamelements:'error',kick:'unavailable'},live:false,me:'Tijme',read:false,accent:'purple',
 notify:{golive:true,sched:true,clips:true,raid:false},mod:{automod:true,links:true,caps:false,raid:true,slow:false},tmpl:'Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜',mq:[{n:'toxic_tony99',t:'[blocked link] free followers here',r:'Spam link'},{n:'anon_4421',t:'you are both trash at this game lol',r:'Harassment, level 2'},{n:'BramBraadworst',t:'GGGGGGGGGGGG LETS GOOOOOOO',r:'Excessive caps'}]};
try{const a=localStorage.getItem('tc-accent');if(a)S.accent=a;const c=localStorage.getItem('tc-collapsed');if(c)S.collapsed=c=='1'}catch(e){}

/* ---------- charts ---------- */
const nice=v=>{const p=10**Math.floor(Math.log10(v||1));const f=v/p;return [1,2,2.5,3,4,5,6,8,10].find(x=>f<=x)*p};
const charts=[];
function lineChart(fig,cfg){
 const s=fig.querySelector('svg'),tip=fig.querySelector('.tip');const id='c'+(uid++);
 const draw=()=>{const W=s.clientWidth,H=s.clientHeight;if(!W||!H)return;const sm=W<520;const m={l:cfg.yw||(sm?34:44),r:cfg.r??12,t:14,b:28};const n=cfg.labels.length;
  const all=cfg.series.flatMap(x=>x.data);const max=cfg.max||nice(Math.max(...all)*1.04/5)*5;const min=cfg.min||0;
  const X=i=>m.l+(W-m.l-m.r)*(n==1?.5:i/(n-1)),Y=v=>H-m.b-(H-m.t-m.b)*(v-min)/(max-min);
  const bw=Math.max(3,Math.min(26,(W-m.l-m.r)/n*.62));const XB=i=>m.l+(W-m.l-m.r)*(i+.5)/n;
  let o=`<defs>${cfg.series.map((x,j)=>`<linearGradient id="${id}g${j}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${x.c}" stop-opacity=".38"/><stop offset="1" stop-color="${x.c}" stop-opacity="0"/></linearGradient>`).join('')}</defs>`;
  for(let t=0;t<=5;t++){const v=min+(max-min)*t/5,y=Y(v);o+=`<line class="gl" x1="${m.l}" x2="${W-m.r}" y1="${y}" y2="${y}"${t?' stroke-dasharray="3 4"':''}/><text class="tk" x="${m.l-8}" y="${y+4}" text-anchor="end">${(cfg.yf||kf)(v)}</text>`}
  const hasBar=cfg.series.some(x=>x.bar);const XX=hasBar?XB:X;
  const step=Math.max(1,Math.ceil(n/(sm?4:W<800?6:9)));
  cfg.labels.forEach((l,i)=>{if(i%step==0||(i==n-1&&(n-1)%step>step/2))o+=`<text class="tk" x="${XX(i)}" y="${H-8}" text-anchor="middle">${esc(l)}</text>`});
  cfg.series.forEach((x,j)=>{
   if(x.bar){o+=x.data.map((v,i)=>`<rect x="${XB(i)-bw/2}" y="${Y(v)}" width="${bw}" height="${Math.max(0,Y(min)-Y(v))}" rx="${Math.min(4,bw/3)}" fill="${x.c}" opacity="${x.op||1}"/>`).join('');return}
   const pts=x.data.map((v,i)=>[XX(i),Y(v)]);let d='';
   pts.forEach((p,i)=>{if(!i){d=`M${p[0]},${p[1]}`;return}const q=pts[i-1];const cx=(q[0]+p[0])/2;d+=x.step?`H${p[0]}V${p[1]}`:`C${cx},${q[1]} ${cx},${p[1]} ${p[0]},${p[1]}`});
   if(x.area)o+=`<path d="${d}L${pts[pts.length-1][0]},${Y(min)}L${pts[0][0]},${Y(min)}Z" fill="url(#${id}g${j})"/>`;
   o+=`<path d="${d}" fill="none" stroke="${x.c}" stroke-width="${x.w||2.25}" ${x.dash?'stroke-dasharray="5 5"':''} stroke-linecap="round"/>`;
   if(x.dots)o+=pts.map(p=>`<circle cx="${p[0]}" cy="${p[1]}" r="3" fill="var(--s1)" stroke="${x.c}" stroke-width="2"/>`).join('');
   if(x.endLabel&&!sm){const p=pts[pts.length-1];o+=`<text x="${p[0]-6}" y="${p[1]-10}" text-anchor="end" font-size="12" font-weight="600" fill="${x.c}" style="paint-order:stroke;stroke:var(--s1);stroke-width:4px">${esc(x.endLabel)}</text>`}
  });
  if(cfg.note&&!sm){const i=cfg.note.i,p=[XX(i),Y(cfg.series[0].data[i])];o+=`<line x1="${p[0]}" x2="${p[0]}" y1="${p[1]-6}" y2="${m.t+6}" stroke="var(--ink3)" stroke-dasharray="2 3"/><text x="${p[0]+(p[0]>W/2?-8:8)}" y="${m.t+10}" text-anchor="${p[0]>W/2?'end':'start'}" font-size="12" fill="var(--ink)" style="paint-order:stroke;stroke:var(--s1);stroke-width:4px">${esc(cfg.note.t)}</text>`}
  o+=`<line id="${id}x" class="gl" y1="${m.t}" y2="${H-m.b}" stroke="var(--line2)" style="display:none"/><g id="${id}d"></g><rect x="${m.l}" y="0" width="${W-m.l-m.r}" height="${H}" fill="transparent"/>`;
  s.innerHTML=o;
  const move=e=>{const b=s.getBoundingClientRect();const px=(e.touches?e.touches[0].clientX:e.clientX)-b.left;let i=hasBar?Math.floor((px-m.l)/((W-m.l-m.r)/n)):Math.round((px-m.l)/((W-m.l-m.r)/(n-1||1)));i=Math.max(0,Math.min(n-1,i));const x=XX(i);
   const ln=s.querySelector('#'+id+'x');ln.setAttribute('x1',x);ln.setAttribute('x2',x);ln.style.display='';
   s.querySelector('#'+id+'d').innerHTML=cfg.series.filter(z=>!z.bar).map(z=>`<circle cx="${x}" cy="${Y(z.data[i])}" r="4.5" fill="${z.c}" stroke="var(--s1)" stroke-width="2"/>`).join('');
   tip.innerHTML=`<b>${esc(cfg.tips?cfg.tips[i]:cfg.labels[i])}</b>`+cfg.series.map(z=>`<div class="tr"><span><i style="background:${z.c}"></i>${esc(z.n)}</span><b class="num" style="margin:0">${(z.f||cfg.yf||fmt)(z.data[i])}</b></div>`).join('');
   tip.style.display='block';const tw=tip.offsetWidth;tip.style.left=Math.min(W-tw,Math.max(0,x+(x>W/2?-tw-14:14)))+'px';tip.style.top='8px'};
  const r=s.querySelector('rect:last-of-type');r.addEventListener('mousemove',move);r.addEventListener('touchstart',move,{passive:true});r.addEventListener('mouseleave',()=>{tip.style.display='none';s.querySelector('#'+id+'x').style.display='none';s.querySelector('#'+id+'d').innerHTML=''});
 };
 const ro=new ResizeObserver(draw);ro.observe(s);charts.push(ro);
}
const spark=(data,c='var(--acc2)')=>{const w=120,h=36,mx=Math.max(...data),mn=Math.min(...data);const pts=data.map((v,i)=>[i/(data.length-1)*w,h-3-(v-mn)/((mx-mn)||1)*(h-6)]);const d=pts.map((p,i)=>(i?'L':'M')+p[0].toFixed(1)+','+p[1].toFixed(1)).join('');const id='sp'+(uid++);
 return `<svg viewBox="0 0 ${w} ${h}" preserveAspectRatio="none"><defs><linearGradient id="${id}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${c}" stop-opacity=".3"/><stop offset="1" stop-color="${c}" stop-opacity="0"/></linearGradient></defs><path d="${d}L${w},${h}L0,${h}Z" fill="url(#${id})"/><path d="${d}" fill="none" stroke="${c}" stroke-width="2" vector-effect="non-scaling-stroke"/></svg>`};
/* ---------- navigation ---------- */
const NAV=[
 {grp:'',items:[['overview','Overview','home']]},
 {grp:'Broadcast',items:[['streams','Stream Management','radio'],['clips','Content & Clips','film']]},
 {grp:'Community',items:[['community','Community','users'],['discord','Discord','discord'],['sessions','Gaming Sessions','pad']]},
 {grp:'Insights',items:[['analytics','Analytics','chart'],['preferences','Settings','cog']]}
];
const TITLES={overview:'Overview',streams:'Stream Management',clips:'Content & Clips',community:'Community',discord:'Discord',sessions:'Gaming Sessions',analytics:'Analytics',preferences:'Settings','design-system':'Design system'};
// nav badges only ever mean "needs your attention"
const counts=()=>({streams:[streams.filter(s=>s.st=='draft'&&s.d>NOW).length,'drafts to publish'],clips:[clips.filter(c=>c.st=='processing'||c.st=='draft').length,'clips to review'],community:[S.mq.length,'held chat messages'],preferences:[Object.values(S.integ).filter(v=>v=='error').length+(['twitch','discord'].filter(k=>S.integ[k]!='connected').length),'integrations need attention']});
const istat=()=>['twitch','discord'].map(k=>{const st=S.integ[k];return `<a class="istat ${st}" href="#preferences" data-act="setjump" data-v="integrations" title="${INT[k].n}: ${STATEL[st]}"><i></i>${INT[k].n}<span>${st=='connected'?'Connected':'Not connected'}</span></a>`}).join('');
const twitchBanner=()=>S.integ.twitch=='connected'?'':`<div class="errbox warn" role="status">${ic('warn')}<div style="flex:1"><b>Twitch is not connected</b><span>You are looking at data from the last sync (today, 14:32). Schedule changes will not reach Twitch until you reconnect.</span></div><button class="btn sm twitch" data-act="connect" data-v="twitch">Reconnect Twitch</button></div>`;
function renderNav(){const c=counts();
 $('#nav').innerHTML=NAV.map(g=>(g.grp?`<div class="grp">${g.grp}</div>`:'')+g.items.map(([id,l,i])=>`<a class="ni${S.page==id?' on':''}" href="#${id}" data-label="${l}" ${S.page==id?'aria-current="page"':''}>${ic(i)}<span>${l}</span>${id=='overview'&&S.live?'<b class="ct live">LIVE</b>':c[id]&&c[id][0]?`<b class="ct${id=='preferences'?' warn':''}" title="${c[id][0]} ${c[id][1]}" aria-label="${c[id][0]} ${c[id][1]}">${c[id][0]}</b>`:''}</a>`).join('')).join('');
 $('#istat').innerHTML=istat();
 const nx=upcoming()[0];$('#nextcard').innerHTML=S.live&&nx?`<span class="bd live">Live</span><b>${esc(nx.t)}</b><span class="dim">236 watching · 1h 12m</span>`:nx?`<span class="dim">Next stream · ${rel(nx.d)}</span><b>${esc(nx.t)}</b><span class="dim">${ft(nx.d)} · ${esc(nx.g)}</span>`:'';
 const tb=[['overview','Home','home'],['streams','Streams','radio'],['+','Create','plus'],['sessions','Sessions','pad'],['more','More','menu']];
 $('#tabbar').innerHTML=tb.map(([id,l,i])=>id=='+'?`<button class="fab" data-act="menu" data-m="m-quick" aria-label="Create">${ic(i)}</button>`:id=='more'?`<button data-act="opennav">${ic(i)}${l}</button>`:`<a href="#${id}" class="${S.page==id?'on':''}">${ic(i)}${l}</a>`).join('');
 $('#ndot').style.display=S.read?'none':'';
 $('#m-notif').innerHTML=`<div class="nh"><b>Notifications</b><button class="btn ghost sm" data-act="readall">Mark all as read</button></div>`+notifs.map(n=>`<div class="nitem${n.u&&!S.read?' unread':''}"><span class="nico">${ic(n.ic,'sm')}</span><div><p>${n.t}</p><small>${ago(n.w)}</small></div></div>`).join('');
}
const P={};

/* ---------- overview ---------- */
P.overview=()=>{const nx=upcoming()[0];const e=ended();const w=(a,b)=>e.filter(s=>s.d>=a&&s.d<b);const l7=w(at(10,21),NOW),p7=w(at(10,14),at(10,21));
 const avg=a=>a.length?a.reduce((t,s)=>t+s.avg,0)/a.length:0,sum=(a,k)=>a.reduce((t,s)=>t+s[k],0),pk=a=>Math.max(0,...a.map(s=>s.peak));
 const k4=[['Average viewers',avg(l7),avg(p7),'eye'],['Followers gained',sum(l7,'fol'),sum(p7,'fol'),'heart'],['Peak viewers',pk(l7),pk(p7),'trend'],['Hours streamed',sum(l7,'dur')/60,sum(p7,'dur')/60,'clock']];
 const live=S.live,s=nx;const todo=clips.filter(c=>c.st=='processing'||c.st=='draft').length;
 const recent=clips.filter(c=>c.st=='published').sort((a,b)=>b.d-a.d).slice(0,4);
 return `
 <div class="ph hello"><div class="tx"><h2>Good afternoon, ${esc(S.me)}</h2><p>${live?'You are live. 236 people are watching and chat is busy.':`Next stream ${rel(nx.d).toLowerCase()} at ${ft(nx.d)}. ${clips.filter(c=>c.st!='published'&&c.st!='archived').length} clips and ${S.mq.length} held chat messages are waiting for you.`}</p></div>
  <div class="acts"><button class="btn pri" data-act="newstream">${ic('plus')}Schedule stream</button></div></div>
 ${twitchBanner()}
 <div class="g c84">
  <section class="card console" aria-label="Stream status">
   <div class="art"><div class="th">${art(s.g,3)}</div><div class="liveband"><div class="row">${live?'<span class="bd live">Live</span><span class="th"><span class="pill">'+ic('eye','sm')+' 236</span></span>':'<span class="bd offline d" style="background:rgba(0,0,0,.55);color:#fff;border-color:transparent">Offline</span>'}</div><div><div class="gname">${esc(s.g)}</div><span class="pill" style="background:rgba(0,0,0,.55);color:#fff;font-size:12px;padding:2px 8px;border-radius:6px;font-weight:600">twitch.tv/troublecouple</span></div></div></div>
   <div class="cbody">
    <div class="row" style="justify-content:space-between"><span class="dim">${live?'Live now · started 13:38':'Next stream · '+rel(nx.d)+', '+fd(nx.d)}</span><span class="bd ${live?'live':'scheduled d'}">${live?'Live':'Scheduled'}</span></div>
    <h3>${esc(s.t)}</h3>
    ${live?`<div class="g c3" style="gap:12px">${[['Viewers','236'],['Chat / min','48'],['New follows','+12']].map(x=>`<div class="kpi"><span class="lb">${x[0]}</span><span class="v" style="font-size:24px">${x[1]}</span></div>`).join('')}</div>`
    :`<div class="countdown"><span class="big">${until(nx.d)}</span><span class="mut">until go-live at ${ft(nx.d)}</span></div>`}
    <div class="meta"><span>${ic('pad','sm')}${esc(s.g)}</span><span>${ic('clock','sm')}${ft(s.d)} to ${ft(new Date(+s.d+s.dur*6e4))}</span><span>${ic('discord','sm')}Alert posts to #announcements</span></div>
    <div class="tags">${s.tags.map(t=>`<span class="tag">${esc(t)}</span>`).join('')}</div>
    <div class="row" style="margin-top:auto"><button class="btn" data-act="editstream" data-id="${s.id}">${ic('edit')}Edit stream</button><button class="btn ghost" data-act="golive">${ic(live?'x':'zap')}${live?'Back to offline view':'Preview live state'}</button></div>
   </div>
  </section>
  <section class="card"><div class="ch"><h3>Last 7 days<span class="sub">Compared with the 7 days before</span></h3><a class="linkish" href="#analytics">Analytics ${ic('right','sm')}</a></div>
   <div class="g c2 kpis" style="gap:22px 18px">${k4.map(([l,v,p,i],j)=>{const d=pct(v,p);return `<div class="kpi"><span class="lb">${ic(i,'sm')}${l}</span><span class="v">${j==3?v.toFixed(1)+'h':fmt(v)}</span><span class="dl ${d>=0?'up':'dn'}">${d>=0?'▲':'▼'} ${Math.abs(d)}%<span>vs ${j==3?p.toFixed(1)+'h':fmt(p)}</span></span></div>`}).join('')}</div>
   <div class="sep"></div>
   <h3 style="font-size:14px;margin-bottom:10px">Quick actions</h3>
   <div class="qa">${[['newsession','pad','Plan a session',''],['announce','discord','Announce on Discord',''],['go','scissors','Review clips',todo,'clips'],['go','shield','Held messages',S.mq.length,'community']].map(([a,i,l,n,v])=>`<button data-act="${a}"${v?` data-v="${v}"`:''}><span class="nico">${ic(i,'sm')}</span><span style="flex:1">${l}</span>${n?`<b class="ct">${n}</b>`:''}</button>`).join('')}</div>
  </section>
 </div>
 <div class="g c84">
  <section class="card"><div class="ch"><h3>${(()=>{const a=ended().slice(-10),b=ended().slice(-20,-10);const d=pct(AV(a),AV(b));return 'Viewers are '+(d>=0?'up ':'down ')+Math.abs(d)+'% over your last ten streams'})()}<span class="sub">Average and peak concurrent viewers per stream</span></h3><div class="legend"><span><i style="background:var(--acc)"></i>Average</span><span><i class="ln" style="background:var(--cyan)"></i>Peak</span></div></div>
   <div class="fig" id="ov-perf" role="img" aria-label="Line chart of average and peak viewers for the last ten streams"><svg></svg><div class="tip"></div></div></section>
  <section class="card"><div class="ch"><h3>Discord activity<span class="sub">TroubleCouple Clubhouse</span></h3><a class="linkish" href="#discord">Manage ${ic('right','sm')}</a></div>
   ${S.integ.discord!='connected'?`<div class="empty" style="padding:24px 8px"><span class="eic" style="background:rgba(88,101,242,.16);color:#9aa3ff;border-color:rgba(88,101,242,.35)">${ic('discord','lg')}</span><h4>Discord is not connected</h4><p style="font-size:13px">Connect your server to see activity here.</p><button class="btn discord sm" data-act="connect" data-v="discord">Connect Discord</button></div>`:`
   <div class="row" style="gap:24px;margin-bottom:14px"><div class="kpi"><span class="lb"><span class="pulse"></span>Online now</span><span class="v" style="font-size:24px">248</span></div><div class="kpi"><span class="lb">Messages today</span><span class="v" style="font-size:24px">1,932</span></div></div>
   <div class="fig h200" id="ov-disc" style="min-height:120px" role="img" aria-label="Bar chart of Discord messages per day, last 14 days"><svg></svg><div class="tip"></div></div>
   <div class="sep"></div>
   ${channels[1].ch.slice(0,3).map(c=>`<div class="chan" style="padding:6px 0">${ic('hash','sm')}<b>${c[0]}</b><span class="act"><i style="width:${c[2]}%"></i></span><small class="num">${fmt(c[1])}</small></div>`).join('')}`}
  </section>
 </div>
 <div class="g c84">
  <section class="card"><div class="ch"><h3>Recent clips<span class="sub">Most recent published clips from your community</span></h3><a class="linkish" href="#clips">All clips ${ic('right','sm')}</a></div>
   <div class="mgrid" style="grid-template-columns:repeat(auto-fill,minmax(180px,1fr))">${recent.map(clipCard).join('')}</div></section>
  <section class="card"><div class="ch"><h3>Upcoming community events</h3><a class="linkish" href="#sessions">Sessions ${ic('right','sm')}</a></div>
   ${events.map(evRow).join('')}</section>
 </div>`};
const evRow=e=>`<div class="evt"><div class="date"><small>${MON[e.d.getMonth()].toUpperCase()}</small><b>${e.d.getDate()}</b></div><div class="tx"><b>${esc(e.t)}</b><span>${DAYS[e.d.getDay()]} ${ft(e.d)} · ${esc(e.k)}</span></div>${ic(e.ic,'sm dim')}</div>`;
const clipCard=c=>`<button class="media" data-act="clip" data-id="${c.id}"><div class="th">${art(c.g,+c.id.slice(1)+11)}<div class="tl"><span class="bd ${c.ty}" style="background:rgba(0,0,0,.6)">${c.ty=='clip'?'Clip':'Highlight'}</span>${c.st!='published'?`<span class="bd ${c.st}" style="background:rgba(0,0,0,.6)">${c.st[0].toUpperCase()+c.st.slice(1)}</span>`:''}</div><span class="play">${ic('play')}</span><div class="ov"><span class="pill">${esc(c.g)}</span><span class="pill">${c.len}</span></div></div><div class="mt"><b>${esc(c.t)}</b><span>${c.ty=='clip'?'Clipped by '+esc(c.by):'Exported by TroubleCouple'} · ${rel(c.d)}</span></div><div class="mstats"><span>${ic('eye','sm')}${kf(c.v)}</span><span>${ic('heart','sm')}${kf(c.l)}</span>${c.v?`<span class="dim">${(c.l/c.v*100).toFixed(1)}% eng.</span>`:''}</div></button>`;
P.overview.mount=()=>{const e=ended().slice(-10);lineChart($('#ov-perf'),{labels:e.map(s=>s.d.getDate()+' '+MON[s.d.getMonth()]),tips:e.map(s=>s.t+' · '+fd(s.d)),series:[{n:'Average',data:e.map(s=>s.avg),c:'var(--acc)',area:1,dots:1},{n:'Peak',data:e.map(s=>s.peak),c:'var(--cyan)',w:1.75,dash:1}],note:{i:e.findIndex(s=>s.id=='p3'),t:'Best: Quota or divorce'}});
 if(!$('#ov-disc'))return;const dd=[1210,1380,1120,1640,1490,2210,2480,1330,1290,1710,1580,2340,2620,1932];lineChart($('#ov-disc'),{labels:dd.map((v,i)=>String(15+i)),tips:dd.map((v,i)=>(15+i)+' Nov'),series:[{n:'Messages',data:dd,c:'#5865f2',bar:1}],yw:34})};

/* ---------- stream management ---------- */
P.streams=()=>{const sel=streams.find(s=>s.id==S.sel)||streams[0];const up=upcoming();
 return `<div class="ph"><div class="tx"><p>Plan, edit and publish your Twitch schedule. Changes sync to Twitch and to <b>#stream-schedule</b> on Discord.</p></div>
  <div class="acts"><div class="seg" role="group" aria-label="View">${[['cal','Calendar','cal'],['list','List','list']].map(([v,l,i])=>`<button class="${S.mtab==v?'on':''}" data-act="mtab" data-v="${v}">${ic(i,'sm')}${l}</button>`).join('')}</div><button class="btn pri" data-act="newstream">${ic('plus')}Create stream</button></div></div>
 ${twitchBanner()}
 ${S.mtab=='cal'?`<div class="g c84" style="align-items:start">
  <section class="card">${calendar()}</section>
  <section class="card detail" aria-live="polite">${streamDetail(sel)}</section>
 </div>`:''}
 <section class="card"><div class="ch"><h3>Upcoming streams<span class="sub">${up.length} planned · ${up.filter(s=>s.st=='draft').length} drafts not yet visible on Twitch</span></h3></div>
  <div class="tw"><table class="stack"><thead><tr><th>Stream</th><th>Date</th><th>Start</th><th class="hide-m">Length</th><th>Status</th><th class="hide-m">Tags</th><th class="r"><span class="sr">Actions</span></th></tr></thead><tbody>
  ${up.map(s=>`<tr class="click" tabindex="0" data-act="selstream" data-id="${s.id}"><td><div class="who"><div class="th" style="width:64px;flex:none;border-radius:8px">${art(s.g,+s.id.slice(1)+2)}</div><div style="min-width:0"><b style="display:block;white-space:normal;line-height:1.3">${esc(s.t)}</b><span class="dim" style="font-size:13px">${esc(s.g)}</span></div></div></td><td class="nw">${rel(s.d)=='Today'||rel(s.d)=='Tomorrow'?rel(s.d):fd(s.d)}</td><td class="num">${ft(s.d)}</td><td class="hide-m nw">${durf(s.dur)}</td><td>${badge(s.st)}</td><td class="hide-m"><div class="tags">${s.tags.slice(0,2).map(t=>`<span class="tag">${esc(t)}</span>`).join('')}${s.tags.length>2?`<span class="tag">+${s.tags.length-2}</span>`:''}</div></td><td class="r"><button class="btn sm icon ghost" data-act="editstream" data-id="${s.id}" data-tip="Edit stream" aria-label="Edit stream">${ic('edit','sm')}</button></td></tr>`).join('')}
  </tbody></table></div></section>
 ${S.mtab=='list'?`<section class="card"><div class="ch"><h3>Past streams</h3><a class="linkish" href="#analytics">Open analytics ${ic('right','sm')}</a></div><div class="tw"><table class="stack"><thead><tr><th>Stream</th><th>Date</th><th class="r">Avg</th><th class="r">Peak</th><th class="r">Followers</th><th>Status</th></tr></thead><tbody>${streams.filter(s=>s.d<NOW).sort((a,b)=>b.d-a.d).map(s=>`<tr class="click" tabindex="0" data-act="selstream" data-id="${s.id}"><td><b>${esc(s.t)}</b><br><span class="dim" style="font-size:13px">${esc(s.g)}</span></td><td class="nw">${fd(s.d)}</td><td class="r num">${s.avg?fmt(s.avg):'–'}</td><td class="r num">${s.peak?fmt(s.peak):'–'}</td><td class="r num">${s.fol?'+'+s.fol:'–'}</td><td>${badge(s.st)}</td></tr>`).join('')}</tbody></table></div></section>`:''}`};
const STL={scheduled:'Scheduled',draft:'Draft',live:'Live',ended:'Ended',cancelled:'Cancelled'};
const badge=st=>`<span class="bd ${st} d">${STL[st]||st}</span>`;
function calendar(){const {y,m}=S.cal;const first=new Date(y,m,1);const off=(first.getDay()+6)%7;const start=new Date(y,m,1-off);let cells='';
 const rows=Math.ceil((off+new Date(y,m+1,0).getDate())/7);for(let i=0;i<rows*7;i++){const d=new Date(start);d.setDate(start.getDate()+i);const ev=streams.filter(s=>sameDay(s.d,d)).map(s=>`<button class="ev ${s.st}${s.id==S.sel?' sel':''}" data-act="selstream" data-id="${s.id}" title="${esc(s.t)}"><b>${ft(s.d)}</b>${esc(s.g)}</button>`).join('')+sessions.filter(s=>sameDay(s.d,d)).map(s=>`<a class="ev sess" href="#sessions" data-act="go" data-v="sessions" title="${esc(s.t)}"><b>${ft(s.d)}</b>${esc(s.g)}</a>`).join('');
  cells+=`<div class="dc${d.getMonth()!=m?' out':''}${sameDay(d,NOW)?' today':''}" data-act="calday" data-d="${isoD(d)}" tabindex="0" role="button" aria-label="${DAYL[d.getDay()]} ${d.getDate()} ${MONL[d.getMonth()]}: plan a stream"><span class="dn">${d.getDate()}</span>${ev}</div>`}
 return `<div class="ch"><h3>${MONL[m]} ${y}</h3><div class="legend hide-m"><span><i style="background:var(--acc)"></i>Scheduled</span><span><i style="background:var(--warn)"></i>Draft</span><span><i style="background:#4b4b5e"></i>Ended</span><span><i style="background:var(--cyan)"></i>Gaming session</span></div><div class="row" style="gap:6px"><button class="btn sm" data-act="calnav" data-v="0">Today</button><button class="btn sm icon" data-act="calnav" data-v="-1" aria-label="Previous month">${ic('left','sm')}</button><button class="btn sm icon" data-act="calnav" data-v="1" aria-label="Next month">${ic('right','sm')}</button></div></div>
 <div class="cal">${['Mon','Tue','Wed','Thu','Fri','Sat','Sun'].map(d=>`<div class="dh">${d}</div>`).join('')}${cells}</div><p class="dim" style="font-size:13px;margin-top:10px">Click an empty day to plan a stream on it. On phones, tap a day to see its streams in the panel below. Times are shown in Amsterdam time (CET).</p>`}
function streamDetail(s){const past=s.st=='ended';return `<div class="th">${art(s.g,+s.id.replace(/\D/g,'')+2)}<div class="ov"><span class="pill">${esc(s.g)}</span>${badge(s.st)}</div></div>
 <h3 style="font-size:18px;margin-bottom:14px">${esc(s.t)}</h3>
 <dl class="dl2"><dt>Category</dt><dd>${esc(s.g)}</dd><dt>Date</dt><dd>${DAYL[s.d.getDay()]} ${s.d.getDate()} ${MONL[s.d.getMonth()]}</dd><dt>Planned start</dt><dd>${ft(s.d)} CET <span class="dim">· ${durf(s.dur)}</span></dd><dt>Status</dt><dd>${badge(s.st)}</dd>
 ${past?`<dt>Average</dt><dd class="num">${fmt(s.avg)} viewers</dd><dt>Peak</dt><dd class="num">${fmt(s.peak)} viewers</dd><dt>Followers</dt><dd class="num">+${s.fol}</dd>`:`<dt>Discord</dt><dd>${s.st=='draft'?'<span class="dim">No alert until published</span>':'Go-live alert in #announcements'}</dd>`}</dl>
 ${s.desc?`<div class="sep"></div><p class="mut">${esc(s.desc)}</p>`:''}
 ${s.tags?`<div class="tags" style="margin-top:12px">${s.tags.map(t=>`<span class="tag">${esc(t)}</span>`).join('')}</div>`:''}
 <div class="row" style="margin-top:18px">${past?`<a class="btn" href="#analytics">${ic('chart')}View analytics</a><button class="btn ghost" data-act="dupstream" data-id="${s.id}">${ic('copy')}Duplicate</button>`:s.st=='cancelled'?`<button class="btn" data-act="dupstream" data-id="${s.id}">${ic('refresh')}Reschedule</button>`:`<button class="btn pri" data-act="editstream" data-id="${s.id}">${ic('edit')}Edit</button><button class="btn" data-act="dupstream" data-id="${s.id}">${ic('copy')}Duplicate</button>${s.st=='draft'?`<button class="btn ok" data-act="publishstream" data-id="${s.id}">${ic('check')}Publish</button>`:''}`}</div>`}

/* ---------- content & clips ---------- */
const filteredClips=()=>{const f=S.cf;let r=clips.filter(c=>(f.ty=='all'||c.ty==f.ty)&&(f.g=='all'||c.g==f.g)&&(f.st=='all'||c.st==f.st)&&(!f.q||(c.t+' '+c.by+' '+c.g).toLowerCase().includes(f.q.toLowerCase())));
 r.sort(f.sort=='views'?(a,b)=>b.v-a.v:f.sort=='eng'?(a,b)=>(b.l/(b.v||1))-(a.l/(a.v||1)):(a,b)=>b.d-a.d);return r};
P.clips=()=>{const f=S.cf;const tv=clips.reduce((t,c)=>t+c.v,0);const act=f.q||f.ty!='all'||f.g!='all'||f.st!='all';
 const opt=(arr,v)=>arr.map(([k,l])=>`<option value="${esc(k)}"${v==k?' selected':''}>${esc(l)}</option>`).join('');
 return `<div class="ph"><div class="tx"><p>${clips.length} clips and highlights with ${kf(tv)} total views. Clips made by your community appear here within a few minutes.</p></div><div class="acts"><button class="btn" data-act="toast" data-t="Sync started|Fetching new clips from Twitch. This usually takes under a minute.">${ic('refresh')}Sync from Twitch</button><button class="btn pri" data-act="toast" data-t="Highlight editor|In the real app this opens the VOD picker to export a new highlight.">${ic('scissors')}New highlight</button></div></div>
 ${twitchBanner()}<section class="card" style="padding:14px 16px"><div class="row" style="gap:10px">
  <div class="withicon" style="flex:1 1 240px">${ic('search')}<input class="in" id="cq" type="search" placeholder="Search titles, clippers or games" value="${esc(f.q)}" aria-label="Search clips"></div>
  <div class="seg" role="group" aria-label="Type">${[['all','All'],['clip','Clips'],['highlight','Highlights']].map(([v,l])=>`<button class="${f.ty==v?'on':''}" data-act="cf" data-k="ty" data-v="${v}">${l}<span class="dim">${v=='all'?clips.length:clips.filter(c=>c.ty==v).length}</span></button>`).join('')}</div>
  <select class="sel sm" id="cg" aria-label="Game" style="width:auto">${opt([['all','All games'],...[...new Set(clips.map(c=>c.g))].map(g=>[g,g])],f.g)}</select>
  <select class="sel sm" id="cs" aria-label="Status" style="width:auto">${opt([['all','Any status'],['published','Published'],['processing','Processing'],['draft','Draft'],['archived','Archived']],f.st)}</select>
  <select class="sel sm" id="co" aria-label="Sort" style="width:auto">${opt([['new','Newest first'],['views','Most viewed'],['eng','Best engagement']],f.sort)}</select>
  <div class="seg" role="group" aria-label="Layout"><button class="${f.view=='grid'?'on':''}" data-act="cf" data-k="view" data-v="grid" aria-label="Grid view">${ic('grid','sm')}</button><button class="${f.view=='list'?'on':''}" data-act="cf" data-k="view" data-v="list" aria-label="List view">${ic('list','sm')}</button></div>
 </div></section>
 <div id="cres">${clipResults()}</div>`};
function clipResults(){const r=filteredClips(),f=S.cf,act=f.q||f.ty!='all'||f.g!='all'||f.st!='all';
 return `<div class="row" style="justify-content:space-between;margin-bottom:14px"><span class="mut">Showing <b style="color:var(--ink)">${r.length}</b> of ${clips.length}</span>${act?`<button class="btn ghost sm" data-act="clearcf">${ic('x','sm')}Clear filters</button>`:''}</div>`+
 (r.length?`<div class="${f.view=='grid'?'mgrid':'mlist'}">${r.map(clipCard).join('')}</div>`:`<div class="card empty"><span class="eic">${ic('film','lg')}</span><h4>No clips match these filters</h4><p>Try another game or status, or clear the search. New clips from tonight's stream will show up here automatically.</p><button class="btn" data-act="clearcf">Clear all filters</button></div>`)}
/* ---------- community ---------- */
const ROLEL={mod:'Moderator',vip:'VIP',sub:'Subscriber',follower:'Follower',banned:'Banned'};
P.community=()=>{const f=S.mf;
 return `<div class="ph"><div class="tx"><p>Everyone who follows, chats and plays with you across Twitch and Discord, in one list.</p></div><div class="acts"><button class="btn" data-act="toast" data-t="Export ready|Member list copied as CSV (13 rows) to your clipboard." data-copy="members">${ic('copy')}Export list</button><button class="btn pri" data-act="newevent">${ic('plus')}Create event</button></div></div>
 <div class="g c4 kpis">${[['Followers','8,412','+312 this month','users'],['Active chatters (30d)','1,206','+8% vs October','msg'],['Subscribers','146','+9 this month','star'],['Discord members','3,184','+41 this week','discord']].map(([l,v,d,i])=>`<div class="card kpi"><span class="lb">${ic(i,'sm')}${l}</span><span class="v">${v}</span><span class="dl up">${d}</span></div>`).join('')}</div>
 <div class="g c84" style="align-items:start">
  <section class="card"><div class="ch"><h3>Members</h3><div class="withicon" style="width:min(240px,100%)">${ic('search')}<input class="in" id="mq" type="search" placeholder="Find a member" value="${esc(f.q)}" aria-label="Find a member" style="height:36px"></div></div>
   <div class="seg" style="margin-bottom:14px">${[['all','All'],['mod','Mods'],['vip','VIPs'],['sub','Subs'],['follower','Followers'],['banned','Banned']].map(([v,l])=>`<button class="${f.role==v?'on':''}" data-act="mrole" data-v="${v}">${l}</button>`).join('')}</div>
   <div id="mres">${memberRows()}</div></section>
  <div class="stackc">
   <section class="card"><div class="ch"><h3>Moderation<span class="sub">This week across Twitch chat and Discord</span></h3></div>
    <div class="g c3" style="gap:10px;margin-bottom:16px">${[['Timeouts','14'],['Bans','2'],['AutoMod holds','37']].map(x=>`<div style="background:var(--s2);border-radius:10px;padding:10px 12px"><div class="dim" style="font-size:12px">${x[0]}</div><b style="font-family:var(--fd);font-size:20px">${x[1]}</b></div>`).join('')}</div>
    <div class="lbl" style="margin-bottom:8px">Held for review <span class="bd warn" style="margin-left:6px">${S.mq.length}</span></div>
    <div id="mqueue">${modQueue()}</div></section>
   <section class="card"><div class="ch"><h3>Recent activity</h3><span class="bd online d">Live feed</span></div>
    ${activity.map(a=>`<div class="li"><span class="nico" style="color:${a.c};background:color-mix(in srgb,${a.c} 16%,transparent)">${ic(a.ic,'sm')}</span><div class="tx"><span style="color:var(--ink);font-size:14px">${a.t}</span><br><span>${ago(a.w)}</span></div></div>`).join('')}</section>
  </div>
 </div>
 <section class="card"><div class="ch"><h3>Community events</h3><a class="linkish" href="#sessions">Gaming sessions ${ic('right','sm')}</a></div>
  <div class="g c4" style="gap:14px">${events.slice(0,4).map((e,i)=>`<div style="border:1px solid var(--line);border-radius:12px;overflow:hidden;background:var(--s2)"><div class="th" style="border-radius:0;aspect-ratio:3/1">${art(['Minecraft','Valorant','Just Chatting','Variety'][i],i+40)}</div><div style="padding:12px 14px"><span class="dim" style="font-size:13px">${fd(e.d)} · ${ft(e.d)}</span><b style="display:block;margin:2px 0 6px">${esc(e.t)}</b><span class="bd ${e.k.startsWith('Discord')?'blue':e.k.startsWith('Gaming')?'acc':'sub'}">${esc(e.k)}</span></div></div>`).join('')}</div></section>`};
function memberRows(){const f=S.mf;const r=members.filter(m=>(f.role=='all'||m.role==f.role)&&(!f.q||m.n.toLowerCase().includes(f.q.toLowerCase())));
 if(!r.length)return `<div class="empty" style="padding:32px 12px"><span class="eic">${ic('search','lg')}</span><h4>No members found</h4><p>Nobody called "${esc(f.q)}" in this group. Check the spelling or switch to All.</p></div>`;
 return `<div class="tw"><table class="stack"><thead><tr><th>Member</th><th>Role</th><th class="hide-m">Since</th><th class="r hide-m">Watch hours</th><th class="r">Last seen</th></tr></thead><tbody>${r.map(m=>`<tr class="click" tabindex="0" data-act="member" data-n="${esc(m.n)}"><td><div class="who">${av(m.n,'sm').replace('</span>',`<i class="st ${m.st}"></i></span>`)}<b>${esc(m.n)}</b></div></td><td><span class="bd ${m.role}">${ROLEL[m.role]}</span></td><td class="hide-m nw dim">${m.since}</td><td class="r num hide-m">${fmt(m.hrs)}</td><td class="r nw ${m.last=='Online'?'':'dim'}" style="${m.last=='Online'?'color:#7ee2a2':''}">${m.last}</td></tr>`).join('')}</tbody></table></div>`}
function modQueue(){if(!S.mq.length)return `<div class="empty" style="padding:20px 8px"><span class="eic" style="width:48px;height:48px">${ic('check')}</span><h4>Queue is clear</h4><p style="font-size:13px">Nice. AutoMod will hold new messages here.</p></div>`;
 return S.mq.map((q,i)=>`<div class="li"><div class="tx"><b>${esc(q.n)}</b><span style="color:var(--ink2);white-space:normal">"${esc(q.t)}"</span><br><span class="bd warn" style="margin-top:4px">${esc(q.r)}</span></div><div class="row" style="gap:6px;flex-wrap:nowrap"><button class="btn sm icon ok" data-act="modq" data-i="${i}" data-v="allow" data-tip="Allow" aria-label="Allow message">${ic('check','sm')}</button><button class="btn sm icon dng" data-act="modq" data-i="${i}" data-v="deny" data-tip="Deny and time out" aria-label="Deny message">${ic('x','sm')}</button></div></div>`).join('')}

/* ---------- discord ---------- */
P.discord=()=>{if(S.integ.discord!='connected')return `<section class="card empty" style="padding:64px 24px"><span class="eic" style="background:rgba(88,101,242,.16);color:#9aa3ff;border-color:rgba(88,101,242,.35)">${ic('discord','lg')}</span><h4>Connect your Discord server</h4><p>Link TroubleCouple Hub to your server to see members and channels, sync subscriber roles and post go-live alerts automatically.</p><div class="row" style="justify-content:center"><button class="btn discord lg" data-act="connect" data-v="discord">${ic('discord')}Connect Discord</button><a class="btn lg" href="#preferences">All integrations</a></div><p class="dim" style="font-size:13px">You need the Manage Server permission. Takes about a minute.</p></section>`;
 const nx=upcoming().find(s=>s.st=='scheduled');
 return `<section class="card srv"><svg class="srvic"><use href="#logo"/></svg><div class="tx"><h3>TroubleCouple Clubhouse</h3><p class="mut" style="margin-top:4px">Server boost level 2 · 9 boosts · created March 2023</p></div>
  <div class="srvstats">${[['3,184','Members'],['248','Online now'],['+41','Joined this week'],['6','Left this week']].map(x=>`<div><b>${x[0]}</b><span>${x[1]}</span></div>`).join('')}</div><a class="btn" href="https://discord.com" target="_blank" rel="noopener">${ic('share')}Open in Discord</a></section>
 <div class="g c84" style="align-items:start">
  <section class="card"><div class="ch"><h3>Stream notifications<span class="sub">What TC Bot posts when you go live or change the schedule</span></h3><button class="btn sm" data-act="toast" data-t="Test message sent|Check #bot-test in your Discord server.">${ic('zap','sm')}Send test</button></div>
   <div class="g c2" style="gap:24px">
    <div class="frm">
     ${[['golive','When I go live'],['sched','When the schedule changes'],['clips','When a clip gets 1,000 views'],['raid','When we raid another channel']].map(([k,l])=>`<label class="sw"><input type="checkbox" data-act="ntog" data-k="${k}"${S.notify[k]?' checked':''}><span class="tr"></span>${l}</label>`).join('')}
     <div class="two"><div class="fld"><label for="nch">Channel</label><select class="sel" id="nch"><option>#announcements</option><option>#stream-schedule</option><option>#general</option></select></div>
     <div class="fld"><label for="nrole">Mention</label><select class="sel" id="nrole"><option>@Stream Pings</option><option>@everyone</option><option>No mention</option></select></div></div>
     <div class="fld"><label for="ntm">Message</label><textarea class="in" id="ntm" rows="3">${esc(S.tmpl)}</textarea><div class="tags">${['{streamer}','{title}','{game}','{role}','{link}'].map(v=>`<button class="tag" data-act="ins" data-v="${v}">${v}</button>`).join('')}</div></div>
    </div>
    <div><div class="dslabel">Preview in #announcements</div><div class="dmsg" id="dprev">${discordPreview(nx)}</div></div>
   </div></section>
  <section class="card"><div class="ch"><h3>TC Bot</h3><span class="bd online d">Online</span></div>
   <div class="botcard" style="margin-bottom:14px"><span class="nico" style="width:48px;height:48px;border-radius:14px;background:#5865f2;color:#fff">${ic('bot','lg')}</span><div><b>TC Bot#4410</b><div class="dim" style="font-size:13px">v2.3.1 · up 18 days · 42 ms latency</div></div></div>
   ${[['Go-live alerts',1],['Clip feed to #clips',1],['Welcome messages',1],['Subscriber role sync',1],['Birthday shout-outs',0]].map(([l,on],i)=>`<div class="setrow" style="padding:10px 0"><div class="tx"><b style="font-weight:500">${l}</b></div><label class="sw"><input type="checkbox" ${on?'checked':''} aria-label="${l}" data-act="toast" data-t="${l} ${on?'paused':'enabled'}|TC Bot picked up the change."><span class="tr"></span></label></div>`).join('')}
   <div class="row" style="margin-top:12px"><button class="btn sm" data-act="botrestart">${ic('refresh','sm')}Restart bot</button><button class="btn sm ghost" data-act="toast" data-t="Bot logs|214 commands handled today, 0 errors.">View logs</button></div></section>
 </div>
 <div class="g c3" style="align-items:start">
  <section class="card"><div class="ch"><h3>Channels</h3><span class="dim" style="font-size:13px">Messages today</span></div>
   ${channels.map(c=>`<div class="ccat">${c.cat}</div>`+c.ch.map(([n,v,a])=>`<div class="chan">${ic(c.v?'vol':'hash','sm')}<b>${n}</b>${c.v?`<small>${v?v+' in voice':'empty'}</small>`:`<span class="act"><i style="width:${a}%"></i></span><small class="num">${fmt(v)}</small>`}</div>`).join('')).join('')}</section>
  <section class="card"><div class="ch"><h3>Recent messages</h3><span class="dim" style="font-size:13px">All channels</span></div>
   ${dmsgs.map(m=>`<div class="msg">${m.bot?`<span class="av sm" style="background:#5865f2">${ic('bot','sm')}</span>`:av(m.n,'sm')}<div class="mb"><b>${esc(m.n)}</b>${m.bot?'<span class="bot" style="font-size:11px;background:#5865f2;color:#fff;padding:0 5px;border-radius:4px;font-weight:600;margin-right:6px">BOT</span>':''}<small>#${m.ch} · ${ago(m.w)}</small><p>${esc(m.t)}</p></div></div>`).join('')}</section>
  <section class="card"><div class="ch"><h3>Roles</h3><button class="btn sm ghost" data-act="toast" data-t="Role editor|In the real app this opens role permissions.">${ic('plus','sm')}New role</button></div>
   ${roles.map(r=>`<div class="role"><i style="background:${r.c}"></i><b>${r.n}</b>${r.sync?'<span class="bd acc">Synced with Twitch</span>':''}<span class="dim num" style="font-size:13px;min-width:44px;text-align:right">${fmt(r.k)}</span></div>`).join('')}</section>
 </div>
 <section class="card"><div class="ch"><h3>Moderation tools<span class="sub">AutoMod and safety settings for the Clubhouse</span></h3><a class="linkish" href="#community">Review queue (${S.mq.length}) ${ic('right','sm')}</a></div>
  <div class="g c2" style="gap:0 32px">${[['automod','AutoMod filter','Hold harassment and slurs for review'],['links','Block unknown links','Only allow links from mods, VIPs and subs'],['caps','Excessive caps filter','Hide messages that are more than 70% capitals'],['raid','Raid protection','Lock new joins for 10 minutes if more than 30 accounts join in a minute'],['slow','Slow mode in #general','Members can send one message every 10 seconds']].map(([k,l,d])=>`<div class="setrow"><div class="tx"><b>${l}</b><span>${d}</span></div><label class="sw"><input type="checkbox" data-act="modtog" data-k="${k}" aria-label="${l}"${S.mod[k]?' checked':''}><span class="tr"></span></label></div>`).join('')}
  <div class="setrow"><div class="tx"><b>Verification level</b><span>Members need a verified email and 5 minutes on Discord</span></div><select class="sel sm" style="width:auto" aria-label="Verification level"><option>Medium</option><option>Low</option><option>High</option></select></div></div></section>`};
function discordPreview(nx){const t=(S.tmpl||'').replace(/\{streamer\}/g,'TroubleCouple').replace(/\{title\}/g,nx.t).replace(/\{game\}/g,nx.g).replace(/\{link\}/g,'twitch.tv/troublecouple');
 const parts=esc(t).replace(/\{role\}/g,'<span class="mention">@Stream Pings</span>').replace(/\*\*(.+?)\*\*/g,'<b>$1</b>');
 return `<span class="av" style="background:#5865f2">${ic('bot','sm')}</span><div style="flex:1;min-width:0"><div style="font-size:14px"><b style="color:#fff">TC Bot</b><span class="bot">BOT</span> <small style="color:#949ba4;font-size:12px">Today at ${ft(nx.d)}</small></div><p style="color:#dbdee1;margin:4px 0 8px;font-size:14px">${parts}</p>
  <div class="embed"><div class="au"><svg class="logo" style="width:20px;height:20px"><use href="#logo"/></svg>TroubleCouple is now live on Twitch</div><span class="t">${esc(nx.t)}</span><span style="font-size:13px">Playing ${esc(nx.g)}</span><div class="th">${art(nx.g,3)}</div></div></div>`}

/* ---------- gaming sessions ---------- */
const sStat=s=>s.p.length>=s.max?'full':(s.d-NOW)<12*36e5?'soon':'open';
const SSL={full:'Full',soon:'Starting soon',open:'Open'};
const joinBtn=(s,cls='')=>{const j=s.p.includes(S.me),w=(s.wait||[]).includes(S.me),f=s.p.length>=s.max;
 return j?`<span class="bd ok d">You're in</span><button class="btn ghost ${cls}" data-act="leave" data-id="${s.id}">Leave</button>`:w?`<button class="btn ${cls}" data-act="leave" data-id="${s.id}">Leave waitlist</button>`:f?`<button class="btn ${cls}" data-act="join" data-id="${s.id}">Join waitlist</button>`:`<button class="btn pri ${cls}" data-act="join" data-id="${s.id}">${ic('plus','sm')}Join</button>`};
const avStack=(p,n=5)=>`<span class="avs">${p.slice(0,n).map(x=>av(x,'xs')).join('')}${p.length>n?`<span class="av xs more">+${p.length-n}</span>`:''}</span>`;
const gCard=s=>{const st=sStat(s);return `<article class="card gcard"><button style="text-align:left;display:block" data-act="session" data-id="${s.id}" aria-label="Open ${esc(s.t)}"><div class="th">${art(s.g,+s.id.slice(1)+20)}<div class="tl"><span class="bd ${st} d" style="background:rgba(0,0,0,.6)">${SSL[st]}</span></div><div class="ov" style="inset:auto 14px 12px"><span class="gname">${esc(s.g)}</span></div></div></button>
 <div class="gb"><h4>${esc(s.t)}</h4><div class="meta"><span>${ic('cal','sm')}${rel(s.d)=='Today'||rel(s.d)=='Tomorrow'?rel(s.d):fd(s.d)} · ${ft(s.d)}</span><span>${ic('monitor','sm')}${s.plat}</span></div>
 <div class="slots"><div class="row" style="justify-content:space-between"><span class="mut" style="font-size:13px"><b style="color:var(--ink)">${s.p.length}</b> of ${s.max} players${s.wait?.length?` · ${s.wait.length} waiting`:''}</span>${avStack(s.p)}</div><div class="bar${st=='full'?' full':''}"><i style="width:${s.p.length/s.max*100}%"></i></div></div>
 <div class="gfoot"><span class="dim" style="font-size:13px;margin-right:auto">Host: ${esc(s.host)}</span>${joinBtn(s,'sm')}</div></div></article>`};
P.sessions=()=>{const up=sessions.filter(s=>s.d>NOW).sort((a,b)=>a.d-b.d);const mine=up.filter(s=>s.p.includes(S.me)||s.host==S.me);const h=up[0];const hs=sStat(h);
 const tabs=[['upcoming','Upcoming',up.length],['mine','Joined by me',mine.length],['past','Past sessions',pastSessions.length]];
 return `<div class="ph"><div class="tx"><p>Play with your community. Sessions show up in Discord and players get a reminder 30 minutes before start.</p></div><div class="acts"><button class="btn pri" data-act="newsession">${ic('plus')}Schedule session</button></div></div>
 <div class="tabs" role="tablist">${tabs.map(([v,l,n])=>`<button role="tab" class="${S.stab==v?'on':''}" aria-selected="${S.stab==v}" data-act="stab" data-v="${v}">${l}<span class="ct">${n}</span></button>`).join('')}</div>
 ${S.stab=='upcoming'?`<section class="card hero"><div class="art"><div class="th">${art(h.g,21)}<div class="ov" style="inset:auto 22px 20px"><span class="gname" style="font-size:clamp(26px,3.4cqw,40px)">${esc(h.g)}</span></div><div class="tl" style="top:18px;left:18px"><span class="bd ${hs} d" style="background:rgba(0,0,0,.6)">${SSL[hs]}</span></div></div></div>
   <div class="hb2"><span class="dim">Next session · ${rel(h.d)} at ${ft(h.d)}</span><h3 style="font-size:24px;letter-spacing:-.02em">${esc(h.t)}</h3><p class="mut">${esc(h.desc)}</p>
   <div class="meta"><span>${ic('monitor','sm')}${h.plat}</span><span>${ic('vol','sm')}Voice: ${h.voice}</span><span>${ic('lock','sm')}${h.who}</span><span>${ic('clock','sm')}Starts in ${until(h.d)}</span></div>
   <div class="slots"><div class="row" style="justify-content:space-between"><span><b>${h.p.length}</b> <span class="mut">of ${h.max} players</span></span>${avStack(h.p,8)}</div><div class="bar"><i style="width:${h.p.length/h.max*100}%"></i></div></div>
   <div class="row">${joinBtn(h,'lg')}<button class="btn lg" data-act="session" data-id="${h.id}">${ic('users','sm')}View players</button></div></div></section>
  <div class="g c3">${up.slice(1).map(gCard).join('')}</div>`
 :S.stab=='mine'?(mine.length?`<div class="g c3">${mine.map(gCard).join('')}</div>`:`<section class="card empty"><span class="eic">${ic('pad','lg')}</span><h4>You have not joined any sessions yet</h4><p>Pick a session from Upcoming, or schedule your own and invite the Clubhouse.</p><button class="btn pri" data-act="stab" data-v="upcoming">Browse sessions</button></section>`)
 :`<section class="card"><div class="tw"><table class="stack"><thead><tr><th>Session</th><th>Date</th><th class="r">Players</th><th>Result</th><th class="hide-m">MVP</th></tr></thead><tbody>${pastSessions.map((p,i)=>`<tr><td><div class="who"><div class="th" style="width:72px;flex:none;border-radius:8px">${art(p.g,i+60)}</div><div><b style="display:block">${esc(p.t)}</b><span class="dim" style="font-size:13px">${esc(p.g)}</span></div></div></td><td class="nw">${fd(p.d)}</td><td class="r num">${p.n}/${p.max}</td><td>${esc(p.res)}</td><td class="hide-m"><div class="who">${av(p.mvp,'xs')}${esc(p.mvp)}</div></td></tr>`).join('')}</tbody></table></div></section>`}`};

/* ---------- analytics ---------- */
const RANGES={'7d':[7,'7 days'],'30d':[30,'30 days'],'90d':[90,'90 days'],'12m':[365,'12 months']};
function rangeData(){const [n]=RANGES[S.range];const a=new Date(+NOW-n*864e5),b=new Date(+a-n*864e5);const e=ended();return {cur:e.filter(s=>s.d>=a&&s.d<NOW),prev:e.filter(s=>s.d>=b&&s.d<a),n}}
const AV=a=>a.length?a.reduce((t,s)=>t+s.avg,0)/a.length:0,SUM=(a,k)=>a.reduce((t,s)=>t+s[k],0);
P.analytics=()=>{const {cur,prev}=rangeData();const lbl=RANGES[S.range][1];
 const K=[['Average viewers',AV(cur),AV(prev),fmt,'eye',cur.map(s=>s.avg)],['Peak viewers',Math.max(0,...cur.map(s=>s.peak)),Math.max(0,...prev.map(s=>s.peak)),fmt,'trend',cur.map(s=>s.peak)],['Followers gained',SUM(cur,'fol'),SUM(prev,'fol'),v=>'+'+fmt(v),'heart',cur.map(s=>s.fol)],['Hours streamed',SUM(cur,'dur')/60,SUM(prev,'dur')/60,v=>v.toFixed(1)+'h','clock',cur.map(s=>s.dur)],['Avg watch time',38+cur.length%5,35+prev.length%4,v=>Math.round(v)+'m','radio',cur.map((s,i)=>30+(s.avg%11))]];
 const d0=pct(AV(cur),AV(prev));
 const best=[...cur].sort((a,b)=>b.avg-a.avg).slice(0,5);
 const cats={};cur.forEach(s=>{(cats[s.g]=cats[s.g]||{h:0,v:0,n:0});cats[s.g].h+=s.dur/60;cats[s.g].v+=s.avg;cats[s.g].n++});const cl=Object.entries(cats).map(([g,c])=>({g,h:c.h,a:c.v/c.n})).sort((a,b)=>b.h-a.h).slice(0,6);const mh=Math.max(...cl.map(c=>c.h),1),ma=Math.max(...cl.map(c=>c.a),1);
 const topc=[...cl].sort((a,b)=>b.a-a.a)[0];
 return `${twitchBanner()}<div class="ph"><div class="tx"><p>Twitch and Discord data for TroubleCouple · last ${lbl} compared with the ${lbl} before · refreshed today at 14:32</p></div><div class="acts"><div class="seg" role="group" aria-label="Date range">${Object.entries(RANGES).map(([k,v])=>`<button class="${S.range==k?'on':''}" data-act="range" data-v="${k}">${v[1]}</button>`).join('')}</div><button class="btn" data-act="exportcsv">${ic('copy')}Copy CSV</button></div></div>
 <div class="g kpis" style="grid-template-columns:repeat(auto-fit,minmax(170px,1fr))">${K.map(([l,v,p,f,i,sd])=>{const d=pct(v,p);return `<div class="card kpi"><span class="lb">${ic(i,'sm')}${l}</span><span class="v">${f(v)}</span><span class="dl ${d>=0?'up':'dn'}">${d>=0?'▲':'▼'} ${Math.abs(d)}%<span>vs ${f(p)}</span></span><div class="spark">${sd.length>1?spark(sd):''}</div></div>`}).join('')}</div>
 <section class="card"><div class="ch"><h3>Average viewers ${d0>=0?'up':'down'} ${Math.abs(d0)}% over the last ${lbl}<span class="sub">${S.range=='12m'?'Monthly average and highest peak':'Every stream in the period'} · hover for details</span></h3><div class="legend"><span><i style="background:var(--acc)"></i>Average viewers</span><span><i class="ln" style="background:var(--cyan)"></i>Peak viewers</span></div></div>
  <div class="fig h320" id="an-main" role="img" aria-label="Line chart of average and peak viewers per stream for the selected range"><svg></svg><div class="tip"></div></div></section>
 <div class="g c2">
  <section class="card"><div class="ch"><h3>61% of viewers are still watching after two hours<span class="sub">Viewer retention, last stream vs your 30-day average</span></h3></div><div class="legend" style="margin-bottom:8px"><span><i class="ln" style="background:var(--acc2)"></i>Nightmare difficulty, no flashlights</span><span><i class="ln" style="background:var(--ink3)"></i>30-day average</span></div><div class="fig" id="an-ret" role="img" aria-label="Retention curve: 61 percent of viewers still watching at two hours, against a 30-day average of 50 percent"><svg></svg><div class="tip"></div></div></section>
  <section class="card"><div class="ch"><h3>Followers gained<span class="sub">${S.range=='12m'?'Per month':'Per stream'} · total +${fmt(SUM(cur,'fol'))}</span></h3></div><div class="fig" id="an-fol" role="img" aria-label="Bar chart of followers gained"><svg></svg><div class="tip"></div></div></section>
 </div>
 <div class="g c2">
  <section class="card"><div class="ch"><h3>${topc?esc(topc.g)+' draws the biggest crowd':'Categories'}<span class="sub">Hours streamed and average viewers per category</span></h3></div>
   <div class="hb"><span class="dim" style="font-size:12px">Category</span><span class="dim" style="font-size:12px">Hours streamed</span><span class="dim" style="font-size:12px;text-align:right">Avg viewers</span>${cl.map(c=>`<span class="nm">${esc(c.g)}</span><span class="bar"><i style="width:${c.h/mh*100}%"></i></span><span class="num" style="text-align:right"><b>${fmt(c.a)}</b> <span class="dim">· ${c.h.toFixed(0)}h</span></span>`).join('')}</div></section>
  <section class="card"><div class="ch"><h3>Community growth<span class="sub">Twitch followers and Discord members, last 12 months</span></h3><div class="legend"><span><i class="ln" style="background:var(--acc)"></i>Followers</span><span><i class="ln" style="background:#5865f2"></i>Discord</span></div></div><div class="fig" id="an-grow" role="img" aria-label="Followers grew from 5,210 to 8,412 and Discord members from 1,960 to 3,184 over 12 months"><svg></svg><div class="tip"></div></div></section>
 </div>
 <div class="g c84" style="align-items:start">
  <section class="card"><div class="ch"><h3>Best performing streams<span class="sub">Top 5 by average viewers in the last ${lbl}</span></h3></div>
   ${best.length?`<div class="tw"><table class="stack"><thead><tr><th>Stream</th><th class="hide-m">Date</th><th class="r">Avg</th><th class="r">Peak</th><th class="r hide-m">Length</th><th class="r">Followers</th></tr></thead><tbody>${best.map((s,i)=>`<tr><td><div class="who"><b style="font-family:var(--fd);color:${i?'var(--ink3)':'var(--acc2)'};width:18px">${i+1}</b><div><b style="display:block;white-space:normal">${esc(s.t)}</b><span class="dim" style="font-size:13px">${esc(s.g)}</span></div></div></td><td class="hide-m nw">${fd(s.d)}</td><td class="r num"><b>${fmt(s.avg)}</b></td><td class="r num">${fmt(s.peak)}</td><td class="r hide-m nw">${durf(s.dur)}</td><td class="r num">+${s.fol}</td></tr>`).join('')}</tbody></table></div>`:`<div class="empty"><span class="eic">${ic('chart','lg')}</span><h4>No streams in this period</h4><p>Pick a longer range to see your best streams.</p></div>`}</section>
  <section class="card"><div class="ch"><h3>Your audience peaks Sunday evening<span class="sub">When followers are online on Twitch, by start hour</span></h3></div>${heat()}</section>
 </div>`};
function heat(){const hrs=['16','17','18','19','20','21','22','23'];const dn=['Mon','Tue','Wed','Thu','Fri','Sat','Sun'];let s=11;const r=()=>(s=s*16807%2147483647)/2147483647;
 let o=`<div class="heat"><span></span>${hrs.map(h=>`<span class="hx">${h}</span>`).join('')}`;dn.forEach((d,i)=>{o+=`<span>${d}</span>`;hrs.forEach((h,j)=>{const v=Math.min(1,.12+(j>2&&j<7?.4:0)+(i>=4?.18:0)+(i==6&&j>=3&&j<=5?.3:0)+r()*.15);o+=`<i style="background:color-mix(in srgb,var(--acc) ${Math.round(v*100)}%,var(--s2))" title="${d} ${h}:00 · ${Math.round(v*100)}% of peak"></i>`})});
 return o+`</div><div class="row" style="margin-top:12px;font-size:12px;color:var(--ink3);gap:8px">Fewer<span style="display:flex;gap:3px">${[15,35,55,75,95].map(p=>`<i style="width:18px;height:10px;border-radius:3px;background:color-mix(in srgb,var(--acc) ${p}%,var(--s2))"></i>`).join('')}</span>More viewers online</div>`}
P.analytics.mount=()=>{const {cur}=rangeData();let L,T,A,PK,F;
 if(S.range=='12m'){const by={};cur.forEach(s=>{const k=s.d.getFullYear()*12+s.d.getMonth();(by[k]=by[k]||[]).push(s)});const ks=Object.keys(by).sort((a,b)=>a-b);L=ks.map(k=>MON[k%12]);T=ks.map(k=>MONL[k%12]+' '+Math.floor(k/12)+' · '+by[k].length+' streams');A=ks.map(k=>Math.round(AV(by[k])));PK=ks.map(k=>Math.max(...by[k].map(s=>s.peak)));F=ks.map(k=>SUM(by[k],'fol'))}
 else{L=cur.map(s=>s.d.getDate()+' '+MON[s.d.getMonth()]);T=cur.map(s=>s.t+' · '+fd(s.d));A=cur.map(s=>s.avg);PK=cur.map(s=>s.peak);F=cur.map(s=>s.fol)}
 if(L.length){const bi=A.indexOf(Math.max(...A));lineChart($('#an-main'),{labels:L,tips:T,series:[{n:'Average viewers',data:A,c:'var(--acc)',area:1,dots:L.length<20},{n:'Peak viewers',data:PK,c:'var(--cyan)',w:1.75,dash:1}],note:{i:bi,t:'Best: '+fmt(A[bi])+' avg'}});
  lineChart($('#an-fol'),{labels:L,tips:T,series:[{n:'Followers',data:F,c:'var(--acc2)',bar:1,f:v=>'+'+v}]})}
 const mins=[0,15,30,45,60,75,90,105,120,135,150,165,180];
 lineChart($('#an-ret'),{labels:mins.map(m=>!m?'Start':m%60?(m>60?Math.floor(m/60)+'h'+(m%60):m+'m'):m/60+'h'),tips:mins.map(m=>m?m+' minutes in':'Stream start'),series:[{n:'Last stream',data:[100,86,78,72,69,66,64,63,61,58,55,52,47],c:'var(--acc2)',area:1},{n:'30-day average',data:[100,80,70,63,59,56,54,52,50,48,45,42,38],c:'var(--ink3)',w:1.75,dash:1}],max:100,yf:v=>Math.round(v)+'%',yw:44});
 const gm=[];let fo=0,dc=0;for(let i=0;i<12;i++){const m=new Date(2025,11+i,1);gm.push(m)}const fol=[5210,5480,5690,5920,6150,6390,6650,6930,7240,7590,7980,8412],dis=[1960,2040,2110,2190,2280,2370,2450,2560,2690,2830,3010,3184];
 lineChart($('#an-grow'),{labels:gm.map(m=>MON[m.getMonth()]),tips:gm.map(m=>MONL[m.getMonth()]+' '+m.getFullYear()),series:[{n:'Twitch followers',data:fol,c:'var(--acc)',area:1,endLabel:'8,412'},{n:'Discord members',data:dis,c:'#5865f2',endLabel:'3,184'}],r:16})};

/* ---------- settings ---------- */
const INT={twitch:{n:'Twitch',c:'#9146ff',ic:'radio',acc:'troublecouple',d:'Stream status, schedule, clips, followers and chat moderation.'},discord:{n:'Discord',c:'#5865f2',ic:'discord',acc:'TroubleCouple Clubhouse',d:'Server stats, roles, TC Bot alerts and moderation.'},youtube:{n:'YouTube',c:'#ff0033',ic:'play',d:'Upload highlights to your YouTube channel automatically.'},streamelements:{n:'StreamElements',c:'#1e2a5a',ic:'zap',d:'Alerts, tips and loyalty points shown alongside Twitch data.'},kick:{n:'Kick',c:'#2b2b36',ic:'radio',d:'Multistream support is not available yet. Planned for 2027.'}};
const STATEL={connected:'Connected',disconnected:'Not connected',error:'Needs attention',unavailable:'Unavailable'};
function integCard(k){const it=INT[k],st=S.integ[k];
 const body=st=='connected'?`<div class="meta"><span>${ic('user','sm')}${it.acc}</span><span>${ic('refresh','sm')}Synced 4 min ago</span>${k=='twitch'?`<span>${ic('lock','sm')}6 permissions</span>`:`<span>${ic('bot','sm')}TC Bot online</span>`}</div>`:st=='error'?`<div class="errbox warn" style="margin-top:10px">${ic('warn')}<div><b>Token expired on 27 Nov</b><span>Alerts from StreamElements are paused until you reconnect.</span></div></div>`:'';
 const a=st=='connected'?`<button class="btn sm" data-act="resync" data-v="${k}">${ic('refresh','sm')}Sync now</button><button class="btn sm ghost" data-act="disconnect" data-v="${k}">Disconnect</button>`:st=='error'?`<button class="btn sm pri" data-act="connect" data-v="${k}">Reconnect</button>`:st=='unavailable'?`<button class="btn sm" disabled>${ic('lock','sm')}Coming soon</button>`:`<button class="btn sm ${k=='twitch'?'twitch':k=='discord'?'discord':'pri'}" data-act="connect" data-v="${k}">Connect ${it.n}</button>`;
 return `<div class="integ ${st}"><span class="ilogo" style="background:${it.c}">${ic(it.ic,'lg')}</span><div class="tx"><h4>${it.n}<span class="bd ${st} d">${STATEL[st]}</span></h4><p>${it.d}</p>${body}</div><div class="acts">${a}</div></div>`}
P.preferences=()=>{const T=[['profile','Profile','user'],['integrations','Integrations','link'],['notifications','Notifications','bell'],['appearance','Appearance','sparkle'],['account','Account','lock']];
 let c='';const t=S.setTab;
 if(t=='profile')c=`<section class="card"><div class="ch"><h3>Profile<span class="sub">Shown to your team and in Discord announcements</span></h3></div>
  <div class="row" style="gap:18px;margin-bottom:22px"><span class="av lg" style="background:linear-gradient(135deg,#8b5cf6,#3b82f6)">T</span><div><b>Profile picture</b><p class="dim" style="font-size:13px">Synced from Twitch. Upload a square image of at least 256 px to override it.</p><div class="row" style="margin-top:8px"><label class="btn sm" for="avup">Upload image</label><input id="avup" type="file" accept="image/*" class="sr" data-act="toast"><button class="btn sm ghost" data-act="toast" data-t="Using Twitch picture|Your avatar is synced from Twitch again.">Use Twitch picture</button></div></div></div>
  <form class="frm" id="pf"><div class="two"><div class="fld" id="f-dn"><label for="dn">Display name</label><input class="in" id="dn" value="${esc(S.me)}" maxlength="25"><span class="msg">${ic('alert','sm')}Display name cannot be empty</span></div><div class="fld"><label for="hd">Twitch handle</label><input class="in" id="hd" value="troublecouple" disabled><span class="hint">Change your handle on Twitch</span></div></div>
  <div class="fld"><label for="bio">Bio</label><textarea class="in" id="bio" maxlength="300">Dutch gaming couple streaming co-op chaos, horror screams and cozy builds four nights a week. Engaged, still undefeated in Mario Kart arguments.</textarea><span class="hint">Shown on your public community page · 300 characters max</span></div>
  <div class="three"><div class="fld"><label for="lang">Language</label><select class="sel" id="lang"><option>English</option><option>Nederlands</option></select></div><div class="fld"><label for="tz">Time zone</label><select class="sel" id="tz"><option>Europe/Amsterdam (CET)</option><option>Europe/London (GMT)</option></select></div><div class="fld"><label for="pr">Pronouns</label><input class="in" id="pr" placeholder="Optional"></div></div>
  <div class="row" style="justify-content:flex-end"><button type="button" class="btn ghost" data-act="go" data-v="preferences">Cancel</button><button class="btn pri" id="pfsave" data-act="saveprofile">Save changes</button></div></form></section>`;
 if(t=='integrations')c=`<section class="card"><div class="ch"><h3>Integrations<span class="sub">Connect the platforms TroubleCouple Hub reads from and posts to</span></h3></div>
  <div class="legend" style="margin-bottom:16px">${['connected','disconnected','error','unavailable'].map(s=>`<span><span class="bd ${s} d">${STATEL[s]}</span></span>`).join('')}</div>
  <div class="stackc" style="gap:12px">${Object.keys(INT).map(integCard).join('')}</div></section>`;
 if(t=='notifications'){const rows=[['Stream starts in 30 minutes',[1,0,1]],['New follower',[1,0,0]],['New subscriber or gifted subs',[1,0,1]],['New clip of your stream',[1,0,0]],['AutoMod held a message',[1,1,1]],['Someone joins your gaming session',[1,0,0]],['Integration needs attention',[1,1,0]],['Weekly performance report',[0,1,0]]];
  c=`<section class="card"><div class="ch"><h3>Notifications<span class="sub">Choose where each update reaches you</span></h3></div><div class="tw"><table class="matrix"><thead><tr><th>Event</th><th>In-app</th><th>Email</th><th>Discord DM</th></tr></thead><tbody>${rows.map(([l,v],i)=>`<tr><td>${l}</td>${v.map((x,j)=>`<td><input type="checkbox" class="chk" aria-label="${l}, ${['In-app','Email','Discord DM'][j]}"${x?' checked':''}></td>`).join('')}</tr>`).join('')}</tbody></table></div>
  <div class="sep"></div><div class="setrow"><div class="tx"><b>Quiet hours</b><span>No push or Discord DMs between 01:00 and 09:00</span></div><label class="sw"><input type="checkbox" checked aria-label="Quiet hours"><span class="tr"></span></label></div><div class="row" style="justify-content:flex-end;margin-top:8px"><button class="btn pri" data-act="toast" data-t="Notification settings saved|Changes apply to new notifications.">Save preferences</button></div></section>`}
 if(t=='appearance')c=`<section class="card"><div class="ch"><h3>Appearance<span class="sub">Changes preview instantly</span></h3></div>
  <div class="lbl" style="margin-bottom:10px">Theme</div><div class="themeopt">${[['midnight','Midnight','#08080c','#15151d'],['oled','OLED black','#000','#0d0d12'],['light','Light (coming soon)','#f4f4f8','#fff']].map(([k,l,a,b])=>`<button class="${(S.bg||'midnight')==k?'on':''}" data-act="bg" data-v="${k}"${k=='light'?' disabled':''}><span class="pv" style="background:${a}"><i style="background:${b}"></i><i style="background:${b}"></i></span>${l}</button>`).join('')}</div>
  <div class="sep"></div><div class="lbl" style="margin-bottom:10px">Accent colour</div><div class="swatches">${[['purple','#8b5cf6','Purple'],['blue','#3b82f6','Electric blue'],['cyan','#0ea5e9','Cyan'],['magenta','#c026d3','Magenta']].map(([k,c,l])=>`<button class="${S.accent==k?'on':''}" style="background:${c}" data-act="accent" data-v="${k}" data-tip="${l}" aria-label="${l}">${S.accent==k?ic('check','sm'):''}</button>`).join('')}</div>
  <div class="sep"></div>
  <div class="setrow"><div class="tx"><b>Density</b><span>Compact reduces padding in cards and tables</span></div><div class="seg">${['comfortable','compact'].map(d=>`<button class="${(S.dens||'comfortable')==d?'on':''}" data-act="dens" data-v="${d}">${d[0].toUpperCase()+d.slice(1)}</button>`).join('')}</div></div>
  <div class="setrow"><div class="tx"><b>Collapse sidebar by default</b><span>Show icons only on desktop</span></div><label class="sw"><input type="checkbox" data-act="collapse"${S.collapsed?' checked':''} aria-label="Collapse sidebar"><span class="tr"></span></label></div>
  <div class="setrow"><div class="tx"><b>Reduce motion</b><span>Follows your system setting automatically</span></div><label class="sw"><input type="checkbox" disabled aria-label="Reduce motion"><span class="tr"></span></label></div></section>`;
 if(t=='account')c=`<section class="card"><div class="ch"><h3>Account</h3></div><div class="frm"><div class="two"><div class="fld"><label for="em">Email</label><input class="in" id="em" type="email" value="hello@troublecouple.tv"></div><div class="fld"><label>Password</label><button class="btn" style="justify-content:flex-start" data-act="toast" data-t="Reset link sent|Check hello@troublecouple.tv for a link to set a new password.">${ic('lock','sm')}Change password</button></div></div>
  <div class="setrow"><div class="tx"><b>Two-factor authentication</b><span>Authenticator app added on 2 March 2026</span></div><span class="bd connected d">On</span></div></div></section>
  <section class="card"><div class="ch"><h3>Team<span class="sub">People who can manage TroubleCouple Hub</span></h3><button class="btn sm" data-act="toast" data-t="Invite sent|Invites expire after 7 days.">${ic('plus','sm')}Invite</button></div>
  ${[['Tijme','Owner','Full access'],['Co-host','Co-owner','Full access'],['NachtUil','Moderator','Community, Discord, clips'],['pixelpanda_','Moderator','Community, clips']].map(([n,r,a])=>`<div class="li">${av(n)}<div class="tx"><b>${n}</b><span>${a}</span></div><span class="bd ${r=='Moderator'?'mod':'acc'}">${r}</span></div>`).join('')}</section>
  <section class="card" style="border-color:color-mix(in srgb,var(--err) 35%,var(--line))"><div class="ch"><h3>Danger zone</h3></div><div class="setrow"><div class="tx"><b>Delete workspace</b><span>Removes all schedules, sessions and settings. Twitch and Discord data stay on those platforms.</span></div><button class="btn dng" data-act="delws">${ic('trash','sm')}Delete</button></div></section>`;
 return `<div class="setwrap"><nav class="subnav" aria-label="Settings sections">${T.map(([k,l,i])=>`<button class="${t==k?'on':''}" data-act="settab" data-v="${k}">${ic(i,'sm')}${l}${k=='integrations'&&S.integ.streamelements=='error'?'<span class="bd warn" style="margin-left:auto;height:20px">1</span>':''}</button>`).join('')}</nav><div class="stackc">${c}</div></div>`};
/* ---------- design system ---------- */
P['design-system']=()=>{const sec=(id,t,p,body)=>`<section class="card dssec" id="ds-${id}"><h3>${t}</h3><p>${p}</p>${body}</section>`;
 const sw=(n,v,u)=>`<div class="swc"><i style="background:${v}"></i><div><b>${n}</b><span>${v} · ${u}</span></div></div>`;
 const secs=[['colour','Colour'],['type','Typography'],['space','Spacing & radius'],['buttons','Buttons'],['inputs','Inputs'],['menus','Dropdowns & tabs'],['badges','Badges'],['cards','Cards'],['overlays','Modals, tooltips & toasts'],['states','Empty, loading & error'],['integrations','Integration states'],['responsive','Responsive'],['inventory','Component inventory'],['review','Review notes']];
 return `<div class="ph"><div class="tx"><h2>Design system</h2><p>The tokens and components every TroubleCouple Hub screen is built from. Names map one-to-one to CSS variables and React components, so this page doubles as the hand-off reference.</p></div></div>
 <nav class="dsnav" aria-label="Design system sections">${secs.map(([k,l])=>`<a href="#design-system" data-act="dsjump" data-v="${k}">${l}</a>`).join('')}</nav>
 ${sec('colour','Colour','Near-black surfaces in four steps, one leading accent (purple, swappable in Appearance), electric blue as support. Red is reserved for live and destructive actions; green and amber only describe state.',
  `<div class="dslabel">Surfaces</div><div class="swg">${sw('bg','#08080c','App background')}${sw('surface-1','#0f0f15','Cards, sidebar')}${sw('surface-2','#15151d','Hover, inset')}${sw('surface-3','#1c1c26','Chips, tracks')}${sw('surface-4','#262633','Selected')}${sw('line','#22222d','Borders')}</div>
  <div class="dslabel" style="margin-top:18px">Text</div><div class="swg">${sw('ink','#eeeef4','Primary text, 16.9:1')}${sw('ink-2','#acacbf','Secondary, 8.6:1')}${sw('ink-3','#8484a0','Meta and labels, 5.3:1')}</div>
  <div class="dslabel" style="margin-top:18px">Brand and state</div><div class="swg">${sw('accent','#8b5cf6','Primary actions, focus')}${sw('accent-2','#a78bfa','Accent text and icons')}${sw('blue','#3b82f6','Support, gradients')}${sw('cyan','#38bdf8','Secondary series')}${sw('live','#f43f5e','Live only')}${sw('success','#22c55e','Connected, scheduled')}${sw('warning','#f5a524','Draft, needs attention')}${sw('danger','#f04848','Errors, destructive')}${sw('discord','#5865f2','Discord surfaces')}${sw('twitch','#9146ff','Twitch connect')}</div>`)}
 ${sec('type','Typography','Sora for titles and numbers that should feel like a scoreboard; Inter for everything you read or click. Minimum size 12px for meta, 14px for interface text.',
  [['Display · Sora 600 · 36/40','<span style="font-family:var(--fd);font-size:36px;font-weight:600;letter-spacing:-.03em">Good afternoon, Tijme</span>'],['H1 page title · Sora 600 · 20','<span style="font-family:var(--fd);font-size:20px;font-weight:600">Stream Management</span>'],['H3 card title · Sora 600 · 16','<span style="font-family:var(--fd);font-size:16px;font-weight:600">Upcoming streams</span>'],['KPI · Sora 600 · 30 tabular','<span style="font-family:var(--fd);font-size:30px;font-weight:600;font-variant-numeric:tabular-nums">8,412</span>'],['Body · Inter 400 · 14/21','<span>The final chapter. Chat picks a punishment for every fail.</span>'],['Label · Inter 600 · 13','<span style="font-size:13px;font-weight:600">Planned start</span>'],['Meta · Inter 400 · 13 ink-3','<span class="dim" style="font-size:13px">Clipped by pixelpanda_ · 2 days ago</span>']].map(([a,b])=>`<div class="typerow"><span>${a}</span>${b}</div>`).join(''))}
 ${sec('space','Spacing & radius','A 4px base. Cards use 20px padding and 20px gaps; 16px on phones. Radius grows with the size of the object.',
  `<div class="g c2"><div>${[4,8,12,16,20,24,32,48].map(n=>`<div class="spc"><b>${n}px</b><i style="width:${n*3}px"></i><span class="dim">space-${n/4}</span></div>`).join('')}</div>
  <div class="demo" style="align-items:flex-end">${[['6','Chips, small'],['10','Buttons, inputs'],['14','Cards'],['20','Modals, phone']].map(([r,l])=>`<div style="text-align:center"><div style="width:84px;height:84px;border-radius:${r}px;background:var(--s3);border:1px solid var(--line2)"></div><div style="font-size:13px;margin-top:6px"><b>${r}px</b><br><span class="dim">${l}</span></div></div>`).join('')}<div style="text-align:center"><div style="width:84px;height:84px;border-radius:14px;background:var(--s1);box-shadow:var(--sh2);border:1px solid var(--line)"></div><div style="font-size:13px;margin-top:6px"><b>Elevation 2</b><br><span class="dim">Menus</span></div></div><div style="text-align:center"><div style="width:84px;height:84px;border-radius:14px;background:var(--acc);box-shadow:var(--glow)"></div><div style="font-size:13px;margin-top:6px"><b>Accent glow</b><br><span class="dim">Primary only</span></div></div></div></div>`)}
 ${sec('buttons','Buttons','One primary action per view. The glow is only used on primary buttons so the main action always reads first.',
  `<div class="dslabel">Variants</div><div class="demo"><button class="btn pri">${ic('plus')}Primary</button><button class="btn">Secondary</button><button class="btn ghost">Ghost</button><button class="btn dng">${ic('trash','sm')}Destructive</button><button class="btn ok">${ic('check','sm')}Confirm</button><button class="btn twitch">${ic('radio','sm')}Connect Twitch</button><button class="btn discord">${ic('discord','sm')}Connect Discord</button></div>
  <div class="dslabel" style="margin-top:18px">Sizes and states</div><div class="demo"><button class="btn pri lg">Large 48</button><button class="btn pri">Default 40</button><button class="btn pri sm">Small 32</button><button class="btn icon" aria-label="Edit" data-tip="Icon button">${ic('edit')}</button><button class="btn pri" disabled>Disabled</button><button class="btn pri loading" aria-label="Loading">Saving</button><button class="btn" data-act="demoload">Click to load</button></div>`)}
 ${sec('inputs','Inputs','42px fields with a visible edge, labels above, help or error below. Focus uses the accent ring; errors replace the hint and never rely on colour alone.',
  `<div class="frm"><div class="three"><div class="fld"><label for="d1">Default</label><input class="in" id="d1" placeholder="Stream title"><span class="hint">Shown on Twitch</span></div><div class="fld bad"><label for="d2">Error</label><input class="in" id="d2" value=""><span class="msg">${ic('alert','sm')}Give the stream a title</span></div><div class="fld"><label for="d3">Disabled</label><input class="in" id="d3" value="troublecouple" disabled></div></div>
  <div class="three"><div class="fld"><label for="d4">Select</label><select class="sel" id="d4"><option>Lethal Company</option><option>Valorant</option></select></div><div class="fld"><label for="d5">With icon</label><div class="withicon">${ic('search')}<input class="in" id="d5" placeholder="Search"></div></div><div class="fld"><span class="lbl">Stepper</span><div class="stepper"><button type="button" data-act="step" data-v="-1" aria-label="Fewer">−</button><output id="dsstep">4</output><button type="button" data-act="step" data-v="1" aria-label="More">+</button></div></div></div>
  <div class="row" style="gap:28px"><label class="sw"><input type="checkbox" checked><span class="tr"></span>Switch on</label><label class="sw"><input type="checkbox"><span class="tr"></span>Switch off</label><label class="sw"><input type="checkbox" disabled><span class="tr"></span>Disabled</label><label class="row" style="gap:8px"><input type="checkbox" class="chk" checked>Checkbox</label></div></div>`)}
 ${sec('menus','Dropdowns & tabs','Menus open below their trigger, close on outside click or Escape. Tabs switch views inside a page; segmented controls switch filters or modes.',
  `<div class="g c2"><div><div class="dslabel">Dropdown</div><div class="mw" style="display:inline-block"><button class="btn" data-act="menu" data-m="m-demo">Stream actions${ic('down','sm')}</button><div class="menu left" id="m-demo"><button class="mi">${ic('edit')}Edit stream</button><button class="mi">${ic('copy')}Duplicate<small>D</small></button><button class="mi">${ic('share')}Share schedule</button><div class="msep"></div><button class="mi dng">${ic('ban')}Cancel stream</button></div></div></div>
  <div><div class="dslabel">Segmented</div><div class="seg"><button class="on">7 days</button><button>30 days</button><button>90 days</button></div></div></div>
  <div class="dslabel" style="margin-top:18px">Tabs</div><div class="tabs" id="dstabs">${['Upcoming','Joined by me','Past sessions'].map((t,i)=>`<button class="${i?'':'on'}" data-act="dstab">${t}<span class="ct">${[6,2,5][i]}</span></button>`).join('')}</div>`)}
 ${sec('badges','Badges','Status badges carry a dot and a word, so state is never colour only. Role badges have no dot.',
  `<div class="dslabel">Stream and session status</div><div class="demo">${['live','scheduled','draft','ended','cancelled'].map(badge).join('')}<span class="bd open">Open</span><span class="bd soon">Starting soon</span><span class="bd full">Full</span></div>
  <div class="dslabel" style="margin-top:14px">Integration status</div><div class="demo">${['connected','disconnected','error','unavailable'].map(s=>`<span class="bd ${s} d">${STATEL[s]}</span>`).join('')}</div>
  <div class="dslabel" style="margin-top:14px">Roles and content</div><div class="demo">${Object.entries(ROLEL).map(([k,l])=>`<span class="bd ${k}">${l}</span>`).join('')}<span class="bd clip">Clip</span><span class="bd highlight">Highlight</span><span class="tag">Tag</span><span class="tag">Removable <button aria-label="Remove">${ic('x','sm')}</button></span></div>`)}
 ${sec('cards','Cards','One card style: surface-1, 1px line, 14px radius. Media cards drop the frame and let the thumbnail carry the shape.',
  `<div class="g c3"><div class="card kpi" style="background:var(--s2)"><span class="lb">${ic('eye','sm')}Average viewers</span><span class="v">205</span><span class="dl up">▲ 10%<span>vs 186</span></span><div class="spark">${spark([150,168,176,189,198,241,168,212])}</div></div>${clipCard(clips[0])}${gCard(sessions[3])}</div>`)}
 ${sec('overlays','Modals, tooltips & toasts','Modals for focused tasks (create, edit, connect), drawers for details you inspect next to a list, toasts for feedback after an action. On phones, modals become bottom sheets.',
  `<div class="demo"><a class="btn" href="#sign-in">${ic('user','sm')}Open sign-in screen</a><button class="btn pri" data-act="newstream">Open create-stream modal</button><button class="btn" data-act="member" data-n="NachtUil">Open member drawer</button><button class="btn" data-act="demotoast" data-v="ok">Success toast</button><button class="btn" data-act="demotoast" data-v="err">Error toast</button><button class="btn" data-act="demotoast" data-v="info">Info toast with undo</button><button class="btn ghost" data-tip="Tooltips explain icon-only buttons">Hover for tooltip</button></div>`)}
 ${sec('states','Empty, loading & error','Every list has an empty state that says why it is empty and what to do next. Loading uses skeletons shaped like the content; errors explain the cause and offer a retry.',
  `<div class="g c3"><div class="statebox empty"><span class="eic">${ic('film','lg')}</span><h4>No clips yet</h4><p>Clips your viewers make during streams will appear here automatically.</p><button class="btn sm">Share clip guide</button></div>
  <div class="statebox" style="padding:20px;display:flex;flex-direction:column;gap:12px"><div class="sk" style="aspect-ratio:16/9"></div><div class="sk" style="height:14px;width:80%"></div><div class="sk" style="height:12px;width:50%"></div><div class="row"><div class="sk" style="width:28px;height:28px;border-radius:50%"></div><div class="sk" style="height:12px;flex:1"></div></div></div>
  <div class="statebox" style="padding:20px;display:flex;flex-direction:column;gap:12px"><div class="errbox">${ic('alert')}<div><b>Could not load analytics</b><span>Twitch returned an error (503). Your data is safe; try again in a minute.</span></div></div><div class="errbox warn">${ic('warn')}<div><b>StreamElements needs attention</b><span>Token expired on 27 Nov.</span></div></div><div class="errbox info">${ic('alert')}<div><b>Draft streams are hidden</b><span>Publish to show them on Twitch.</span></div></div><div class="row"><div class="spin" style="width:24px;height:24px;border-width:2px"></div><span class="mut">Connecting to Twitch…</span></div></div></div>`)}
 ${sec('integrations','Integration states','Twitch and Discord status is visible in three places: the sidebar footer, a banner on every page that depends on the platform, and Settings. Each state pairs a colour with a word and an action.',
  `<div class="stackc" style="gap:12px">${integCard('twitch')}${(()=>{const o=S.integ.discord;S.integ.discord='disconnected';const h=integCard('discord');S.integ.discord=o;return h})()}${integCard('streamelements')}${integCard('kick')}</div><div class="dslabel" style="margin-top:16px">Sidebar status pills</div><div class="istats" style="max-width:240px;display:flex"><span class="istat connected"><i></i>Twitch<span>Connected</span></span><span class="istat disconnected"><i></i>Discord<span>Not connected</span></span></div>
  <div class="dslabel" style="margin-top:16px">Page banner when Twitch is disconnected</div>${(()=>{const o=S.integ.twitch;S.integ.twitch='disconnected';const h=twitchBanner();S.integ.twitch=o;return h})()}`)}
 ${sec('responsive','Responsive','Desktop is the full experience. Use the Desktop / Tablet / Mobile switch at the top of the page to preview each layout live.',
  `<div class="g c3">${[['Desktop · 1100px and up','Expanded sidebar with labels, collapsible to a 76px rail. Two-column page grids, full tables.','monitor'],['Tablet · 681 to 1100px','Icon rail with hover labels. Page grids stack to one column, KPI rows go to two, search collapses to an icon.','tablet'],['Mobile · up to 680px','Sidebar becomes a drawer, bottom tab bar with a create button, tables become stacked rows, modals become bottom sheets.','phone']].map(([t,d,i],j)=>`<div style="border:1px solid var(--line);border-radius:12px;padding:16px;display:flex;flex-direction:column;gap:8px"><span class="nico" style="background:color-mix(in srgb,var(--acc) 18%,transparent);color:var(--acc2)">${ic(i)}</span><b>${t}</b><p class="mut" style="font-size:13px">${d}</p><button class="btn sm" style="align-self:flex-start;margin-top:auto" data-act="device" data-v="${['desktop','tablet','mobile'][j]}">Preview</button></div>`).join('')}</div>`)}
 ${sec('inventory','Component inventory','Suggested React components and their props. Every screen in this prototype is composed from these; nothing is one-off except the chart drawings.',
  `<div class="tw"><table class="stack"><thead><tr><th>Component</th><th>Props and variants</th><th class="hide-m">Used on</th></tr></thead><tbody>${[
  ['AppShell, Sidebar, TopBar, MobileTabBar','collapsed, activeRoute, badges, integrationStatus','Every page'],
  ['PageHeader','description, actions (one primary)','Every page'],
  ['Card, CardHeader','title, subtitle, action link','Every page'],
  ['Button','variant: primary | secondary | ghost | danger | confirm | twitch | discord · size: sm | md | lg · icon, loading, disabled','Every page'],
  ['Badge','status: live | scheduled | draft | ended | cancelled | open | soon | full | connected | disconnected | error | unavailable · role variants','Every page'],
  ['KpiTile','label, value, delta, previous, sparkline','Overview, Analytics, Community'],
  ['LineChart','series[] (line | area | bar | dashed), labels, tooltip formatter, annotation','Overview, Analytics, Discord'],
  ['BarList, Heatmap','rows, value formatter','Analytics'],
  ['StreamCalendar, StreamDetail, StreamForm','month, selected stream, onCreate on empty day','Stream Management'],
  ['MediaCard, ClipFilters','clip, layout: grid | list','Overview, Content & Clips'],
  ['GameCard, SessionHero, SessionForm, JoinButton','session, joined, waitlisted, full','Gaming Sessions'],
  ['MemberTable, MemberDrawer, ModQueue','members, role filter, queue items','Community'],
  ['IntegrationCard, ConnectFlow, IntegrationBanner','provider, state, steps','Settings, Discord, all Twitch pages'],
  ['Modal, Drawer, Toast, Menu, Tooltip, Tabs, SegmentedControl','open, onClose; toast kind: success | error | info, undo','Everywhere'],
  ['EmptyState, Skeleton, ErrorBox','icon, title, body, action · ErrorBox tone: error | warning | info','Everywhere']].map(r=>`<tr><td><b>${r[0]}</b></td><td class="mut">${r[1]}</td><td class="hide-m dim">${r[2]}</td></tr>`).join('')}</tbody></table></div>`)}
 ${sec('review','Review notes','What changed in the design review, so the build follows the final version.',
  `<div class="g c2" style="gap:12px 32px">${[
  ['Added screens','Sign-in with Twitch and a first-run setup step; disconnected states for Twitch (banner on Overview, Streams, Clips, Analytics) and Discord (Overview card and Discord page); a failed-connection screen.'],
  ['Calmer dashboard','The header keeps one primary action. Secondary actions moved into a Quick actions block with their to-do counts, which also fills the empty space under Last 7 days.'],
  ['Consistent badges','Sidebar counts now only mean "needs your attention" (drafts, clips to review, held messages, integration problems). All status badges carry a dot and a word. Full sessions are amber, not red, because full is not an error.'],
  ['Clearer joining','A joined session shows a "You\'re in" badge next to a quiet Leave button, instead of one button with two meanings.'],
  ['Readable charts','Rounder axis ticks, readable retention labels (15m, 1h, 1h30), one delta format (▲ / ▼ with the previous value) everywhere, and text descriptions for screen readers.'],
  ['Interaction states','Dates in the past are rejected in stream and session forms, analytics shows a skeleton while a range loads, and table rows and calendar days work with the keyboard.'],
  ['Mobile and tablet','Header actions fill the width, the stream detail image no longer spills out of its card, a lone KPI spans the row, and tapping a calendar day on a phone opens that day\'s stream.']].map(([t,d])=>`<div style="padding:12px 0;border-top:1px solid var(--line)"><b>${t}</b><p class="mut" style="font-size:14px;margin-top:4px">${d}</p></div>`).join('')}</div>`)}`};

/* ---------- overlays ---------- */
const layer=()=>$('#layer');
let lastFocus=null;
function modal(html,cls=''){lastFocus=D.activeElement;layer().innerHTML=`<div class="overlay" data-act="closebg"><div class="modal ${cls}" role="dialog" aria-modal="true">${html}</div></div>`;setTimeout(()=>{const f=layer().querySelector('input:not([type=hidden]):not([disabled]),textarea,select,.btn.pri');f&&f.focus()},30)}
function drawer(html){lastFocus=D.activeElement;layer().innerHTML=`<div class="overlay" data-act="closebg" style="padding:0"><aside class="drawer" role="dialog" aria-modal="true">${html}</aside></div>`}
function closeLayer(){layer().innerHTML='';lastFocus&&lastFocus.focus&&lastFocus.focus()}
const mhd=(t,p)=>`<div class="mhd"><div><h3>${t}</h3>${p?`<p>${p}</p>`:''}</div><button class="ib" data-act="close" aria-label="Close">${ic('x')}</button></div>`;
function toast(t,s='',k='ok',undo){const el=D.createElement('div');el.className='toast '+k;el.innerHTML=`<span class="nico">${ic(k=='err'?'alert':k=='info'?'zap':'check','sm')}</span><div class="tx"><b>${esc(t)}</b>${s?`<span>${esc(s)}</span>`:''}</div>${undo?`<button class="btn sm ghost">Undo</button>`:''}<button class="ib" style="width:28px;height:28px" aria-label="Dismiss">${ic('x','sm')}</button>`;
 $('#toasts').appendChild(el);const kill=()=>el.remove();el.querySelector('.ib').onclick=kill;if(undo)el.querySelector('.btn').onclick=()=>{undo();kill()};setTimeout(kill,undo?7000:4200)}

let tmpTags=[];
function streamForm(s,copy){const ed=s&&!copy;const base=s||{t:'',g:'Lethal Company',d:at(11,13,20),dur:180,st:'scheduled',desc:'',tags:['English']};const d=copy?new Date(+base.d+7*864e5):base.d;if(copy&&d<NOW)d.setTime(+NOW+2*864e5);
 tmpTags=[...(base.tags||[])];
 modal(mhd(ed?'Edit stream':'Schedule a stream',ed?'Changes sync to Twitch and update the Discord schedule post.':'Adds the stream to your Twitch schedule and the Clubhouse calendar.')+`
 <form class="mbd frm" id="sf" novalidate data-id="${ed?s.id:''}">
  <div class="fld" id="f-t"><label for="st">Stream title</label><input class="in" id="st" maxlength="140" value="${esc(base.t)}" placeholder="e.g. Lethal Company with chat: quota or bust"><span class="hint"><span id="stc">${base.t.length}</span>/140 · shown on Twitch and in the go-live alert</span><span class="msg">${ic('alert','sm')}Give the stream a title so viewers know what to expect</span></div>
  <div class="two"><div class="fld"><label for="sg">Category</label><select class="sel" id="sg">${Object.keys(G).map(g=>`<option${g==base.g?' selected':''}>${esc(g)}</option>`).join('')}</select></div>
  <div class="fld"><span class="lbl">Status</span><div class="seg" id="sst">${['scheduled','draft'].map(v=>`<button type="button" class="${base.st==v||(v=='scheduled'&&base.st!='draft')?'on':''}" data-act="pickst" data-v="${v}">${v=='scheduled'?'Scheduled':'Draft'}</button>`).join('')}</div></div></div>
  <div class="three"><div class="fld" id="f-sd"><label for="sd">Date</label><input class="in" id="sd" type="date" min="2026-11-28" value="${isoD(d)}"><span class="msg">${ic('alert','sm')}Pick a time in the future</span></div><div class="fld"><label for="sti">Planned start</label><input class="in" id="sti" type="time" value="${ft(base.d)}"></div><div class="fld"><label for="sdu">Length</label><select class="sel" id="sdu">${[60,90,120,150,180,210,240,300,360,720].map(m=>`<option value="${m}"${m==base.dur?' selected':''}>${durf(m)}</option>`).join('')}</select></div></div>
  <div class="fld"><label for="sde">Description</label><textarea class="in" id="sde" rows="3" placeholder="What is the plan? Any giveaways or viewer games?">${esc(base.desc||'')}</textarea></div>
  <div class="fld"><label for="stg">Tags</label><div class="in" style="height:auto;min-height:42px;display:flex;flex-wrap:wrap;gap:6px;padding:7px 8px;align-items:center" id="tagbox"></div><span class="hint">Press Enter to add · up to 10 tags · suggestions: ${['Co-op','Horror','Dutch','Viewer games','Giveaway'].map(t=>`<button type="button" class="linkish" data-act="addtag" data-v="${t}">${t}</button>`).join(', ')}</span></div>
  <label class="sw"><input type="checkbox" id="sdisc" checked><span class="tr"></span>Post a go-live alert in #announcements</label>
 </form>
 <div class="mft">${ed?`<button class="btn dng left" data-act="delstream" data-id="${s.id}">${ic('trash','sm')}Delete</button>`:''}<button class="btn ghost" data-act="close">Cancel</button><button class="btn pri" data-act="savestream">${ed?'Save changes':'Schedule stream'}</button></div>`);
 renderTags();$('#st').addEventListener('input',e=>{$('#stc').textContent=e.target.value.length;$('#f-t').classList.remove('bad')});}
function renderTags(){const b=$('#tagbox');if(!b)return;b.innerHTML=tmpTags.map((t,i)=>`<span class="tag">${esc(t)}<button type="button" data-act="rmtag" data-i="${i}" aria-label="Remove ${esc(t)}">${ic('x','sm')}</button></span>`).join('')+`<input id="stg" style="border:0;background:none;outline:none;flex:1;min-width:90px;height:26px;font-size:14px" placeholder="${tmpTags.length?'':'Add a tag'}">`;
 $('#stg').addEventListener('keydown',e=>{if(e.key=='Enter'){e.preventDefault();const v=e.target.value.trim();if(v&&tmpTags.length<10&&!tmpTags.includes(v)){tmpTags.push(v);renderTags();$('#stg').focus()}}else if(e.key=='Backspace'&&!e.target.value&&tmpTags.length){tmpTags.pop();renderTags();$('#stg').focus()}})}
function saveStream(){const t=$('#st').value.trim();if(!t){$('#f-t').classList.add('bad');$('#st').focus();return}
 const [y,m,d]=$('#sd').value.split('-').map(Number),[h,mi]=$('#sti').value.split(':').map(Number);const dt=new Date(y,m-1,d,h||20,mi||0);if(!(dt>NOW)){$('#f-sd').classList.add('bad');$('#sd').focus();return}const id=$('#sf').dataset.id;const st=$('#sst .on').dataset.v;
 const o={t,g:$('#sg').value,d:dt,dur:+$('#sdu').value,st,desc:$('#sde').value.trim(),tags:[...tmpTags]};
 if(id)Object.assign(streams.find(s=>s.id==id),o);else{o.id='s'+(100+uid++);streams.push(o)}
 S.sel=id||o.id;S.cal={y:dt.getFullYear(),m:dt.getMonth()};closeLayer();
 toast(id?'Stream updated':st=='draft'?'Draft saved':'Stream scheduled',`${fd(dt)} at ${ft(dt)} · ${o.g}${st=='draft'?' · not visible on Twitch yet':' · synced to Twitch'}`);
 if(S.page=='streams')render();else location.hash='streams'}

function sessionForm(){let n=4;modal(mhd('Schedule a gaming session','Invite your community to play. The session is posted in #game-night.')+`
 <form class="mbd frm" id="gf" novalidate>
  <div class="fld"><span class="lbl">Game</span><div class="gpick">${['Lethal Company','Valorant','Minecraft','Phasmophobia','Rocket League','Helldivers 2','Jackbox Party Pack',"Baldur's Gate 3"].map((g,i)=>`<label><input type="radio" name="gg" value="${esc(g)}"${i?'':' checked'}><span class="th">${art(g,i+80)}</span><span>${esc(g)}</span></label>`).join('')}</div></div>
  <div class="fld" id="f-gt"><label for="gt">Session title</label><input class="in" id="gt" placeholder="e.g. Viewer crew #13"><span class="msg">${ic('alert','sm')}Add a title for the session</span></div>
  <div class="three"><div class="fld" id="f-gd"><label for="gd">Date</label><input class="in" id="gd" type="date" min="2026-11-28" value="2026-12-05"><span class="msg">${ic('alert','sm')}Pick a future date</span></div><div class="fld"><label for="gti">Start time</label><input class="in" id="gti" type="time" value="21:00"></div><div class="fld"><span class="lbl">Max players</span><div class="stepper"><button type="button" data-act="gstep" data-v="-1" aria-label="Fewer players">−</button><output id="gmax">${n}</output><button type="button" data-act="gstep" data-v="1" aria-label="More players">+</button></div></div></div>
  <div class="three"><div class="fld"><label for="gp">Platform</label><select class="sel" id="gp"><option>PC</option><option>Cross-play</option><option>PlayStation</option><option>Xbox</option><option>Switch</option><option>Browser</option></select></div><div class="fld"><label for="gv">Voice channel</label><select class="sel" id="gv"><option>Squad 1</option><option>Squad 2</option><option>Lobby</option><option>Stream stage</option></select></div><div class="fld"><label for="gw">Who can join</label><select class="sel" id="gw"><option>Everyone</option><option>Discord members</option><option>Subscribers</option><option>VIPs and mods</option></select></div></div>
  <div class="fld"><label for="gde">Notes for players</label><textarea class="in" id="gde" rows="2" placeholder="Rules, mods to install, what to bring"></textarea></div>
  <label class="sw"><input type="checkbox" id="gme" checked><span class="tr"></span>Add me as a player</label>
 </form><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn pri" data-act="savesession">Schedule session</button></div>`,'wide')}
function saveSession(){const t=$('#gt').value.trim();if(!t){$('#f-gt').classList.add('bad');$('#gt').focus();return}const [y,m,d]=$('#gd').value.split('-').map(Number),[h,mi]=$('#gti').value.split(':').map(Number);if(!(new Date(y,m-1,d,h,mi)>NOW)){$('#f-gd').classList.add('bad');return}
 const s={id:'g'+(100+uid++),g:$('[name=gg]:checked').value,t,d:new Date(y,m-1,d,h||21,mi||0),plat:$('#gp').value,max:+$('#gmax').textContent,p:$('#gme').checked?[S.me]:[],host:S.me,voice:$('#gv').value,who:$('#gw').value,desc:$('#gde').value.trim()||'No notes yet.'};
 sessions.push(s);closeLayer();S.stab='upcoming';toast('Session scheduled',`${s.g} · ${fd(s.d)} at ${ft(s.d)} · posted in #game-night`);if(S.page=='sessions')render();else location.hash='sessions'}
function sessionModal(id){const s=sessions.find(x=>x.id==id);const st=sStat(s);
 modal(`<div class="th" style="border-radius:18px 18px 0 0;aspect-ratio:3/1">${art(s.g,+s.id.slice(1)+20)}<div class="ov" style="inset:auto 20px 14px"><span class="gname">${esc(s.g)}</span><span class="bd ${st}" style="background:rgba(0,0,0,.6)">${SSL[st]}</span></div></div>`+mhd(esc(s.t),`${DAYL[s.d.getDay()]} ${s.d.getDate()} ${MONL[s.d.getMonth()]} at ${ft(s.d)} · ${s.plat} · ${s.voice}`)+`
 <div class="mbd"><p class="mut" style="margin-bottom:16px">${esc(s.desc)}</p><div class="row" style="justify-content:space-between;margin-bottom:10px"><span class="lbl">Players · ${s.p.length} of ${s.max}</span><span class="dim" style="font-size:13px">${esc(s.who)}</span></div>
 <div class="g c2" style="gap:8px">${s.p.map(p=>`<div class="who" style="padding:8px 10px;border-radius:10px;background:var(--s2)">${av(p,'sm')}<b>${esc(p)}</b>${p==s.host?'<span class="bd acc" style="margin-left:auto">Host</span>':''}${p==S.me&&p!=s.host?'<span class="bd ok" style="margin-left:auto">You</span>':''}</div>`).join('')}${Array.from({length:Math.max(0,s.max-s.p.length)}).slice(0,6).map(()=>`<div class="who" style="padding:8px 10px;border-radius:10px;border:1px dashed var(--line2);color:var(--ink3)"><span class="av sm" style="background:var(--s3);color:var(--ink3)">${ic('plus','sm')}</span>Open slot</div>`).join('')}</div>
 ${s.wait?.length?`<div class="lbl" style="margin:16px 0 8px">Waitlist</div><div class="row">${s.wait.map(p=>`<span class="tag">${esc(p)}</span>`).join('')}</div>`:''}</div>
 <div class="mft"><button class="btn ghost left" data-act="toast" data-t="Invite link copied|Share it in Discord or Twitch chat.">${ic('link','sm')}Copy invite</button>${joinBtn(s)}</div>`)}
function joinSession(id,join){const s=sessions.find(x=>x.id==id);const full=s.p.length>=s.max;
 if(join){if(full){(s.wait=s.wait||[]).push(S.me);toast('Added to the waitlist',`You are number ${s.wait.length} for ${s.t}. We will DM you on Discord if a slot opens.`,'info')}else{s.p.push(S.me);toast('You joined the session',`${s.g} · ${rel(s.d)} at ${ft(s.d)}. Reminder 30 minutes before start.`,'ok',()=>{s.p=s.p.filter(p=>p!=S.me);rerender()})}}
 else{s.p=s.p.filter(p=>p!=S.me);if(s.wait)s.wait=s.wait.filter(p=>p!=S.me);toast('You left the session',s.t,'info',()=>{s.p.push(S.me);rerender()})}
 rerender()}
const rerender=()=>{const open=layer().querySelector('.modal')&&layer().innerHTML.includes('Players ·');render(true);if(open){const id=layer().querySelector('[data-act=join],[data-act=leave]')?.dataset.id;id&&sessionModal(id)}};

function clipModal(id){const c=clips.find(x=>x.id==id);modal(`<div class="th" style="border-radius:18px 18px 0 0">${art(c.g,+c.id.slice(1)+11)}<span class="play" style="opacity:1;width:64px;height:64px">${ic('play','lg')}</span><div class="ov"><span class="pill">${esc(c.g)}</span><span class="pill">${c.len}</span></div></div>`+mhd(esc(c.t),`${c.ty=='clip'?'Clipped by '+esc(c.by):'Highlight exported by TroubleCouple'} · ${fd(c.d)} at ${ft(c.d)}`)+`
 <div class="mbd"><div class="g c3" style="gap:12px;margin-bottom:16px">${[['Views',fmt(c.v)],['Likes',fmt(c.l)],['Engagement',c.v?(c.l/c.v*100).toFixed(1)+'%':'–']].map(x=>`<div style="background:var(--s2);border-radius:10px;padding:10px 12px"><div class="dim" style="font-size:12px">${x[0]}</div><b style="font-family:var(--fd);font-size:20px">${x[1]}</b></div>`).join('')}</div>
 <div class="fld"><label for="cst">Status</label><select class="sel" id="cst" data-id="${c.id}">${['published','processing','draft','archived'].map(s=>`<option value="${s}"${c.st==s?' selected':''}>${s[0].toUpperCase()+s.slice(1)}</option>`).join('')}</select></div></div>
 <div class="mft"><button class="btn ghost left" data-act="copylink" data-id="${c.id}">${ic('link','sm')}Copy link</button><button class="btn" data-act="toast" data-t="Shared to #clips|TC Bot posted the clip in Discord.">${ic('discord','sm')}Share to Discord</button><button class="btn pri" data-act="close">Done</button></div>`)}
function memberDrawer(n){const m=members.find(x=>x.n==n);drawer(`<div class="mhd" style="padding-bottom:16px;border-bottom:1px solid var(--line)"><div class="row" style="gap:14px;flex-wrap:nowrap">${av(m.n,'lg')}<div><h3>${esc(m.n)}</h3><div class="row" style="gap:6px;margin-top:6px"><span class="bd ${m.role}">${ROLEL[m.role]}</span>${m.subm?`<span class="bd sub">${m.subm} months subbed</span>`:''}</div></div></div><button class="ib" data-act="close" aria-label="Close">${ic('x')}</button></div>
 <div class="mbd" style="flex:1"><div class="g c2" style="gap:10px;margin-bottom:18px">${[['Watch hours',fmt(m.hrs)],['Chat messages',fmt(m.msgs)],['Following since',m.since],['Last seen',m.last]].map(x=>`<div style="background:var(--s2);border-radius:10px;padding:10px 12px"><div class="dim" style="font-size:12px">${x[0]}</div><b>${x[1]}</b></div>`).join('')}</div>
 <div class="lbl" style="margin-bottom:8px">Recent activity</div>${[['msg','Chatted during Nightmare difficulty, no flashlights','2 days ago'],['scissors','Created a clip: The scream that woke the neighbours','2 days ago'],['pad','Joined Lethal Company viewer crew #12','Today'],['discord','Active in #general and #game-night','Today']].map(a=>`<div class="li">${`<span class="nico">${ic(a[0],'sm')}</span>`}<div class="tx"><b style="font-weight:500;white-space:normal">${a[1]}</b><span>${a[2]}</span></div></div>`).join('')}
 <div class="fld" style="margin-top:18px"><label for="mn">Private mod note</label><textarea class="in" id="mn" rows="2" placeholder="Only visible to your team"></textarea></div></div>
 <div class="mft"><button class="btn left" data-act="toast" data-t="${esc(m.n)} is now a VIP|They get the VIP badge on Twitch and the VIP role on Discord.">${ic('star','sm')}Give VIP</button><button class="btn" data-act="toast" data-t="${esc(m.n)} timed out for 10 minutes|Applied on Twitch and Discord.">Timeout</button><button class="btn dng" data-act="toast" data-t="Ban needs confirmation|In the real app you confirm the reason before banning." data-k="err">${ic('ban','sm')}Ban</button></div>`)}
function connectFlow(k,step=0){const it=INT[k];const tw=k=='twitch',dc=k=='discord';const total=dc?3:2;
 const steps=`<div class="steps">${Array.from({length:total+1}).map((_,i)=>`<i class="${i<=step?'on':''}"></i>`).join('')}</div>`;
 const btnc=tw?'twitch':dc?'discord':'pri';
 if(step==0)return modal(mhd(`Connect ${it.n}`,it.d)+`<div class="mbd">${steps}<div class="lbl" style="margin-bottom:6px">TroubleCouple Hub will be able to:</div>${(tw?['Read your stream status, schedule and analytics','Create and edit scheduled streams','Read and manage clips','Moderate chat (timeouts, bans, AutoMod)']:dc?['Read server members, channels and roles','Add TC Bot to post go-live alerts','Manage roles for subscriber sync','Use moderation tools you enable']:['Read your channel and upload videos','Publish highlights you approve']).map(p=>`<div class="perm">${ic('check','sm')}${p}</div>`).join('')}<div class="errbox info" style="margin-top:14px">${ic('lock')}<div><b>You stay in control</b><span>You can disconnect at any time from Settings. We never post without your approval.</span></div></div></div><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn ${btnc}" data-act="cstep" data-v="${k}" data-s="${dc?1:2}">${ic(it.ic,'sm')}Authorize on ${it.n}</button></div>`,'narrow');
 if(dc&&step==1)return modal(mhd('Choose a server','Only servers where you have Manage Server permission are listed.')+`<div class="mbd frm">${steps}${[['TroubleCouple Clubhouse','3,184 members · you are Owner',1],['Squad Goals NL','42 members · you are Admin',0]].map(([n,d,c])=>`<label class="opt"><input type="radio" name="srv"${c?' checked':''}><span class="ilogo" style="width:40px;height:40px;background:${c?'url(#lg)':'#3b3f8f'}">${c?'<svg class="logo" style="width:40px;height:40px"><use href="#logo"/></svg>':'S'}</span><span class="tx"><b>${n}</b><span>${d}</span></span></label>`).join('')}</div><div class="mft"><button class="btn ghost" data-act="cstep" data-v="${k}" data-s="0">Back</button><button class="btn discord" data-act="cstep" data-v="${k}" data-s="3">Add TC Bot</button></div>`,'narrow');
 if(step==total){modal(`<div class="mbd" style="text-align:center;padding:40px 24px">${steps}<div class="spin" style="margin:24px auto 18px"></div><h3 style="font-size:18px">Waiting for ${it.n}…</h3><p class="mut" style="margin-top:6px">Finish signing in on the ${it.n} window. This page updates by itself.</p></div><div class="mft"><button class="btn ghost" data-act="close">Cancel</button></div>`,'narrow');
  setTimeout(()=>{if(!layer().innerHTML.includes('Waiting for '+it.n))return;if(k=='youtube'){modal(mhd('Could not connect YouTube','')+`<div class="mbd"><div class="errbox">${ic('alert')}<div><b>This Google account has no YouTube channel</b><span>Sign in with the account that owns the TroubleCouple channel, or create a channel first. Nothing was changed.</span></div></div></div><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn pri" data-act="connect" data-v="youtube">${ic('refresh','sm')}Try again</button></div>`,'narrow');return}S.integ[k]='connected';modal(`<div class="mbd" style="text-align:center;padding:36px 24px"><div class="steps">${Array.from({length:total+1}).map(()=>'<i class="on"></i>').join('')}</div><span class="eic" style="width:64px;height:64px;border-radius:18px;display:grid;place-items:center;margin:20px auto 16px;background:color-mix(in srgb,var(--ok) 15%,transparent);color:#6ee29a">${ic('check','lg')}</span><h3 style="font-size:20px">${it.n} connected</h3><p class="mut" style="margin-top:6px">${tw?'Signed in as troublecouple. Your schedule, clips and analytics are syncing now.':dc?'TC Bot joined TroubleCouple Clubhouse. Go-live alerts will post in #announcements.':'Connected. You can now publish highlights.'}</p></div><div class="mft"><button class="btn pri" data-act="close">Done</button></div>`,'narrow');render(true)},1600)}}
function disconnectFlow(k){const it=INT[k];modal(mhd(`Disconnect ${it.n}?`,'')+`<div class="mbd"><p class="mut" style="margin-bottom:12px">While ${it.n} is disconnected:</p>${(k=='twitch'?['Your schedule stops syncing to Twitch','Clips and analytics stop updating','Chat moderation tools are turned off']:['TC Bot stops posting go-live alerts','Subscriber roles stop syncing','The Discord page shows a connect prompt']).map(p=>`<div class="perm">${ic('x','sm')}${p}</div>`).join('').replace(/class="i sm"/g,'class="i sm" style="color:#ff8a8a"')}</div><div class="mft"><button class="btn ghost" data-act="close">Keep connected</button><button class="btn dng" data-act="dodisc" data-v="${k}">Disconnect</button></div>`,'narrow')}

/* ---------- search ---------- */
function searchIndex(){return [...Object.entries(TITLES).map(([k,l])=>({l,s:'Page',h:'#'+k,i:'right'})),...streams.map(s=>({l:s.t,s:'Stream · '+fd(s.d),a:'selstream',id:s.id,i:'radio'})),...clips.map(c=>({l:c.t,s:'Clip · '+c.g,a:'clip',id:c.id,i:'film'})),...members.map(m=>({l:m.n,s:'Member · '+ROLEL[m.role],a:'member',n:m.n,i:'user'})),...sessions.map(s=>({l:s.t,s:'Session · '+s.g,a:'session',id:s.id,i:'pad'}))]}
function doSearch(q){const m=$('#m-search');q=q.trim().toLowerCase();if(!q){m.classList.remove('open');return}const r=searchIndex().filter(x=>(x.l+' '+x.s).toLowerCase().includes(q)).slice(0,8);
 m.innerHTML=r.length?`<div class="mh">Results for "${esc(q)}"</div>`+r.map((x,i)=>x.h?`<a class="mi${i?'':' hl'}" href="${x.h}">${ic(x.i)}<span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap">${esc(x.l)}</span><small>${esc(x.s)}</small></a>`:`<button class="mi${i?'':' hl'}" data-act="${x.a}" data-id="${x.id||''}" data-n="${esc(x.n||'')}">${ic(x.i)}<span style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap">${esc(x.l)}</span><small>${esc(x.s.split(' · ')[0])}</small></button>`).join(''):`<div class="empty" style="padding:24px 12px"><h4 style="font-size:15px">Nothing found for "${esc(q)}"</h4><p style="font-size:13px">Try a game, a stream title or a member name.</p></div>`;m.classList.add('open')}
/* ---------- sign-in & first-run setup ---------- */
P['sign-in']=()=>{const st=S.auth||0;const right=st<2?`<div class="authcard">
  <svg class="logo" style="width:48px;height:48px"><use href="#logo"/></svg>
  <div><h2 style="font-size:28px;letter-spacing:-.025em">Sign in to TroubleCouple Hub</h2><p class="mut" style="margin-top:8px">Use the Twitch account of the channel you stream on. Moderators sign in with their own Twitch account after accepting an invite.</p></div>
  <button class="btn twitch lg${st==1?' loading':''}" style="width:100%" data-act="signin">${ic('radio')}Continue with Twitch</button>
  <div class="or"><span>or</span></div>
  <button class="btn lg" style="width:100%" data-act="toast" data-t="Discord sign-in|Available for moderators who were invited through Discord.">${ic('discord')}Continue with Discord</button>
  <p class="dim" style="font-size:13px">We only ask for the permissions the hub needs. You can review them before you approve.</p></div>`
 :`<div class="authcard"><span class="bd connected d" style="align-self:flex-start">Signed in as troublecouple</span><div><h2 style="font-size:28px;letter-spacing:-.025em">Welcome, Tijme. ${(()=>{const n=(S.integ.discord=='connected'?0:1)+(S.invited?0:1);return n?(n==1?'One step':'Two steps')+' left.':'You are all set.'})()}</h2><p class="mut" style="margin-top:8px">You can do these later from Settings.</p></div>
  <div class="setup">
   <div class="sstep done"><span class="nico">${ic('check','sm')}</span><div class="tx"><b>Connect Twitch</b><span>Schedule, clips and analytics are syncing.</span></div></div>
   <div class="sstep${S.integ.discord=='connected'?' done':''}"><span class="nico">${S.integ.discord=='connected'?ic('check','sm'):'2'}</span><div class="tx"><b>Connect Discord</b><span>${S.integ.discord=='connected'?'TC Bot is in TroubleCouple Clubhouse.':'Post go-live alerts and sync subscriber roles.'}</span></div>${S.integ.discord=='connected'?'':`<button class="btn sm discord" data-act="connect" data-v="discord">Connect</button>`}</div>
   <div class="sstep${S.invited?' done':''}"><span class="nico">${S.invited?ic('check','sm'):'3'}</span><div class="tx"><b>Invite your co-host</b><span>${S.invited?'Invite sent. It expires in 7 days.':'They get full access with their own Twitch login.'}</span>${S.invited?'':`<div class="row" style="margin-top:10px;flex-wrap:nowrap"><input class="in" id="inv" placeholder="Twitch username" aria-label="Co-host Twitch username" style="height:36px"><button class="btn sm" data-act="invite">Invite</button></div>`}</div></div>
  </div>
  <a class="btn pri lg" href="#overview" style="width:100%">Go to dashboard</a></div>`;
 return `<div class="authwrap"><div class="authart">${art('Variety',7)}<div class="authcopy"><div class="row" style="gap:12px"><svg class="logo" style="width:40px;height:40px"><use href="#logo"/></svg><span class="bname" style="font-size:18px;display:block">TroubleCouple<small style="color:rgba(255,255,255,.75)">Creator hub</small></span></div>
  <h2>Streams, clips, community and Discord in one place.</h2>
  <ul>${['Plan your Twitch schedule and post it to Discord automatically','Play with your community: sessions, slots and waitlists','See what works with clear stream analytics'].map(t=>`<li>${ic('check','sm')}${t}</li>`).join('')}</ul></div></div>
  <div class="authside">${right}</div></div>`};
/* ---------- router ---------- */
function render(keep){charts.splice(0).forEach(r=>r.disconnect());const auth=S.page=='sign-in';$('#app').classList.toggle('auth',auth);if(auth){$('#auth').innerHTML=P['sign-in']();D.title='Sign in · TroubleCouple Hub';return}$('#auth').innerHTML='';const main=$('#main'),y=main.scrollTop;
 $('#view').innerHTML=P[S.page]();$('#ptitle').textContent=TITLES[S.page];D.title=(S.page=='overview'?'':TITLES[S.page]+' · ')+'TroubleCouple Hub';renderNav();
 P[S.page].mount&&P[S.page].mount();main.scrollTop=keep?y:0}
function route(){const h=location.hash.slice(1);S.page=P[h]?h:'overview';$('#app').classList.remove('navopen');closeMenus();render()}
const closeMenus=()=>$$('.menu.open').forEach(m=>m.classList.remove('open'));
const applyPrefs=()=>{const r=D.documentElement;S.accent=='purple'?delete r.dataset.accent:r.dataset.accent=S.accent;(S.bg||'midnight')=='midnight'?delete r.dataset.bg:r.dataset.bg=S.bg;S.dens=='compact'?r.dataset.density='compact':delete r.dataset.density;$('#app').classList.toggle('collapsed',S.collapsed)};
const copy=(txt,t,s)=>{const done=()=>toast(t,s);try{navigator.clipboard.writeText(txt).then(done,()=>toast('Copy was blocked',"Your browser didn't allow clipboard access here.",'err'))}catch(e){toast('Copy was blocked',"Your browser didn't allow clipboard access here.",'err')}};
const loadBtn=(b,ms,fn)=>{b.classList.add('loading');setTimeout(()=>{b.classList.remove('loading');fn&&fn()},ms)};

/* ---------- actions ---------- */
const A={
 device:b=>{const v=b.dataset.v;$('#stage').className='stage '+v;$$('#dev button').forEach(x=>x.classList.toggle('on',x.dataset.v==v));setTimeout(()=>window.dispatchEvent(new Event('resize')),50)},
 collapse:()=>{S.collapsed=!S.collapsed;applyPrefs();try{localStorage.setItem('tc-collapsed',S.collapsed?'1':'0')}catch(e){}},
 opennav:()=>$('#app').classList.add('navopen'),
 closenav:()=>$('#app').classList.remove('navopen'),
 menu:b=>{const m=$('#'+b.dataset.m);const o=m.classList.contains('open');closeMenus();if(!o)m.classList.add('open')},
 readall:()=>{S.read=true;renderNav();$('#m-notif').classList.add('open')},
 go:b=>{location.hash=b.dataset.v},
 toast:b=>{if(!b.dataset.t)return;const [t,s]=b.dataset.t.split('|');if(b.dataset.copy=='members'){copy('name,role,since,watch_hours\n'+members.map(m=>[m.n,ROLEL[m.role],m.since,m.hrs].join(',')).join('\n'),'Member list copied','13 rows as CSV');return}toast(t,s,b.dataset.k||'ok')},
 switchme:()=>{S.me=S.me=='Tijme'?'Co-host':'Tijme';$('#mename').textContent=S.me;$('.me .av').textContent=S.me[0];$('.me .who small').textContent=S.me=='Tijme'?'Owner':'Co-owner';const alt=$('[data-act=switchme]');alt.innerHTML=`${av(S.me=='Tijme'?'Co-host':'Tijme','xs')}${S.me=='Tijme'?'Co-host':'Tijme'}<small>${S.me=='Tijme'?'Co-owner':'Owner'}</small>`;closeMenus();render(true);toast('Switched account','You are now managing as '+S.me+'.','info')},
 newstream:()=>{closeMenus();streamForm()},
 editstream:b=>{closeMenus();streamForm(streams.find(s=>s.id==b.dataset.id))},
 dupstream:b=>streamForm(streams.find(s=>s.id==b.dataset.id),true),
 savestream:()=>saveStream(),
 pickst:b=>{$$('#sst button').forEach(x=>x.classList.toggle('on',x==b))},
 addtag:b=>{if(!tmpTags.includes(b.dataset.v)&&tmpTags.length<10){tmpTags.push(b.dataset.v);renderTags()}},
 rmtag:b=>{tmpTags.splice(+b.dataset.i,1);renderTags()},
 delstream:b=>{if(b.dataset.c){const i=streams.findIndex(s=>s.id==b.dataset.id);const [gone]=streams.splice(i,1);S.sel=upcoming()[0].id;closeLayer();render(true);toast('Stream deleted',gone.t,'info',()=>{streams.push(gone);S.sel=gone.id;render(true)})}else{b.dataset.c=1;b.innerHTML=ic('trash','sm')+'Click again to delete'}},
 publishstream:b=>{const s=streams.find(x=>x.id==b.dataset.id);s.st='scheduled';render(true);toast('Stream published',`${s.t} is now on your Twitch schedule.`)},
 selstream:b=>{closeMenus();const s=streams.find(x=>x.id==b.dataset.id);S.sel=s.id;S.cal={y:s.d.getFullYear(),m:s.d.getMonth()};S.mtab='cal';if(S.page!='streams')location.hash='streams';else{render(true);const d=$('.detail');d&&d.getBoundingClientRect().top>innerHeight*.7&&d.scrollIntoView({block:'start'})}},
 calnav:b=>{const v=+b.dataset.v;if(!v)S.cal={y:2026,m:10};else{const d=new Date(S.cal.y,S.cal.m+v,1);S.cal={y:d.getFullYear(),m:d.getMonth()}}render(true)},
 calday:b=>{const [y,m,d]=b.dataset.d.split('-').map(Number);const dt=new Date(y,m-1,d,20);const on=streams.filter(s=>sameDay(s.d,dt));if(on.length&&$('#app').offsetWidth<=680){A.selstream({dataset:{id:on[0].id}});return}if(dt<new Date(2026,10,28)){toast('That day has passed','Pick today or a later date to plan a stream.','info');return}streamForm({t:'',g:'Lethal Company',d:dt,dur:180,st:'scheduled',desc:'',tags:['English']},false);$('#sf').dataset.id=''},
 mtab:b=>{S.mtab=b.dataset.v;render(true)},
 golive:()=>{S.live=!S.live;render(true)},
 cf:b=>{S.cf[b.dataset.k]=b.dataset.v;render(true)},
 clearcf:()=>{Object.assign(S.cf,{q:'',ty:'all',g:'all',st:'all'});render(true)},
 clip:b=>{closeMenus();if(S.page!='clips'&&S.page!='overview'&&S.page!='design-system')location.hash='clips';clipModal(b.dataset.id)},
 copylink:b=>copy('https://clips.twitch.tv/troublecouple-'+b.dataset.id,'Link copied','Paste it anywhere to share the clip.'),
 mrole:b=>{S.mf.role=b.dataset.v;render(true)},
 member:b=>{closeMenus();if(!['community','design-system'].includes(S.page))location.hash='community';memberDrawer(b.dataset.n)},
 modq:b=>{const q=S.mq.splice(+b.dataset.i,1)[0];$('#mqueue').innerHTML=modQueue();renderNav();toast(b.dataset.v=='allow'?'Message allowed':'Message denied',b.dataset.v=='allow'?`${q.n}'s message is now visible in chat.`:`${q.n} was timed out for 10 minutes.`,b.dataset.v=='allow'?'ok':'info')},
 newevent:()=>modal(mhd('Create community event','Shows on the Community page and as a Discord scheduled event.')+`<form class="mbd frm" novalidate><div class="fld" id="f-en"><label for="en">Event name</label><input class="in" id="en" placeholder="e.g. Discord movie night"><span class="msg">${ic('alert','sm')}Name the event</span></div><div class="three"><div class="fld"><label for="ek">Type</label><select class="sel" id="ek"><option>Discord event</option><option>Stream event</option><option>Gaming session</option></select></div><div class="fld"><label for="ed">Date</label><input class="in" type="date" id="ed" value="2026-12-16"></div><div class="fld"><label for="et">Time</label><input class="in" type="time" id="et" value="20:30"></div></div></form><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn pri" data-act="saveevent">Create event</button></div>`,'narrow'),
 saveevent:()=>{const n=$('#en').value.trim();if(!n){$('#f-en').classList.add('bad');return}const [y,m,d]=$('#ed').value.split('-').map(Number),[h,mi]=$('#et').value.split(':').map(Number);const e={d:new Date(y,m-1,d,h,mi),t:n,k:$('#ek').value,ic:'cal'};events.push(e);events.sort((a,b)=>a.d-b.d);closeLayer();render(true);toast('Event created',`${n} · ${fd(e.d)} at ${ft(e.d)}`)},
 announce:()=>{closeMenus();modal(mhd('Post a Discord announcement','TC Bot posts it as an embed in the channel you pick.')+`<form class="mbd frm" novalidate><div class="two"><div class="fld"><label for="ac">Channel</label><select class="sel" id="ac"><option>#announcements</option><option>#general</option><option>#game-night</option></select></div><div class="fld"><label for="ar">Mention</label><select class="sel" id="ar"><option>@Stream Pings</option><option>No mention</option><option>@everyone</option></select></div></div><div class="fld" id="f-am"><label for="am">Message</label><textarea class="in" id="am" rows="4">Tonight at 20:00: the It Takes Two finale! Chat decides our punishments. Who is staying up with us?</textarea><span class="msg">${ic('alert','sm')}Write a message first</span></div></form><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn discord" data-act="sendann">${ic('discord','sm')}Post now</button></div>`)},
 sendann:b=>{if(!$('#am').value.trim()){$('#f-am').classList.add('bad');return}loadBtn(b,900,()=>{closeLayer();toast('Announcement posted','TC Bot posted in '+$('#ac')?.value||'#announcements')})},
 newsession:()=>{closeMenus();sessionForm()},
 savesession:()=>saveSession(),
 gstep:b=>{const o=$('#gmax');o.textContent=Math.max(2,Math.min(32,+o.textContent+ +b.dataset.v))},
 step:b=>{const o=$('#dsstep');o.textContent=Math.max(1,Math.min(16,+o.textContent+ +b.dataset.v))},
 stab:b=>{S.stab=b.dataset.v;render(true)},
 session:b=>{closeMenus();if(S.page!='sessions'&&S.page!='design-system')location.hash='sessions';sessionModal(b.dataset.id)},
 join:b=>joinSession(b.dataset.id,true),
 leave:b=>joinSession(b.dataset.id,false),
 range:b=>{S.range=b.dataset.v;$$('[data-act=range]').forEach(x=>x.classList.toggle('on',x==b));$('#view').classList.add('isload');setTimeout(()=>{$('#view').classList.remove('isload');render(true)},450)},
 setjump:(b,e)=>{S.setTab=b.dataset.v;if(S.page=='preferences'){e.preventDefault();render(true)}},
 signout:()=>{S.auth=0},
 signin:b=>{S.auth=1;b.classList.add('loading');setTimeout(()=>{S.auth=2;S.integ.twitch='connected';render()},1300)},
 invite:()=>{const v=$('#inv').value.trim();if(!v){$('#inv').focus();return}S.invited=1;render();toast('Invite sent','@'+v+' can sign in with Twitch to join as co-owner.')},
 exportcsv:()=>{const {cur}=rangeData();copy('date,title,category,avg_viewers,peak_viewers,followers,minutes\n'+cur.map(s=>[isoD(s.d),'"'+s.t+'"',s.g,s.avg,s.peak,s.fol,s.dur].join(',')).join('\n'),'CSV copied',cur.length+' streams from the last '+RANGES[S.range][1])},
 ntog:b=>{S.notify[b.dataset.k]=b.checked;toast(b.checked?'Alert turned on':'Alert turned off',b.parentElement.textContent.trim(),'info')},
 modtog:b=>{S.mod[b.dataset.k]=b.checked;toast('Moderation updated',b.getAttribute('aria-label')+(b.checked?' is on':' is off'),'info')},
 ins:b=>{const t=$('#ntm');const p=t.selectionStart??t.value.length;t.value=t.value.slice(0,p)+b.dataset.v+t.value.slice(p);S.tmpl=t.value;$('#dprev').innerHTML=discordPreview(upcoming().find(s=>s.st=='scheduled'));t.focus()},
 botrestart:b=>loadBtn(b,1400,()=>toast('TC Bot restarted','Back online in 1.2 s · 39 ms latency')),
 settab:b=>{S.setTab=b.dataset.v;render(true)},
 connect:b=>connectFlow(b.dataset.v,0),
 cstep:b=>connectFlow(b.dataset.v,+b.dataset.s),
 disconnect:b=>disconnectFlow(b.dataset.v),
 dodisc:b=>{const k=b.dataset.v;S.integ[k]='disconnected';closeLayer();render(true);toast(INT[k].n+' disconnected',k=='discord'?'The Discord page now shows a connect prompt.':'Sync is paused until you reconnect.','info',()=>{S.integ[k]='connected';render(true)})},
 resync:b=>loadBtn(b,1200,()=>toast(INT[b.dataset.v].n+' synced','Everything is up to date.')),
 saveprofile:b=>{const v=$('#dn').value.trim();if(!v){$('#f-dn').classList.add('bad');$('#dn').focus();return}$('#f-dn').classList.remove('bad');loadBtn(b,900,()=>{S.me=v;$('#mename').textContent=v;$('.me .av').textContent=v[0].toUpperCase();toast('Profile saved','Your team sees the new details right away.')})},
 accent:b=>{S.accent=b.dataset.v;applyPrefs();try{localStorage.setItem('tc-accent',S.accent)}catch(e){}render(true)},
 bg:b=>{S.bg=b.dataset.v;applyPrefs();render(true)},
 dens:b=>{S.dens=b.dataset.v;applyPrefs();render(true)},
 delws:()=>modal(mhd('Delete this workspace?','This cannot be undone.')+`<div class="mbd frm"><div class="errbox">${ic('alert')}<div><b>All schedules, sessions and settings will be removed</b><span>Your Twitch channel and Discord server are not affected.</span></div></div><div class="fld"><label for="cfm">Type <b>TroubleCouple</b> to confirm</label><input class="in" id="cfm" autocomplete="off"></div></div><div class="mft"><button class="btn ghost" data-act="close">Cancel</button><button class="btn dng" id="cfmb" disabled data-act="dodel">Delete workspace</button></div>`,'narrow'),
 dodel:()=>{closeLayer();toast('Nothing was deleted','This is a design prototype, so the workspace stays.','info')},
 demoload:b=>loadBtn(b,1500,()=>toast('Loaded','Buttons show a spinner while an action runs.')),
 demotoast:b=>{const v=b.dataset.v;v=='ok'?toast('Stream scheduled','Sat 5 Dec at 19:00 · synced to Twitch'):v=='err'?toast('Could not save stream','Twitch did not respond. Your changes are kept, try again.','err'):toast('Clip archived','Who left the van door open?!','info',()=>toast('Clip restored'))},
 dstab:b=>$$('#dstabs button').forEach(x=>x.classList.toggle('on',x==b)),
 dsjump:b=>{const t=$('#ds-'+b.dataset.v);t&&t.scrollIntoView({block:'start'})},
 close:()=>closeLayer(),
 closebg:(b,e)=>{if(e.target==b)closeLayer()}
};
D.addEventListener('click',e=>{const b=e.target.closest('[data-act]');if(!e.target.closest('.mw'))closeMenus();
 if(!b){return}if(b.tagName=='A'&&b.dataset.act=='dsjump')e.preventDefault();const f=A[b.dataset.act];if(!f)return;
 if(b.closest('.menu')&&b.dataset.act!='menu'&&b.dataset.act!='readall')closeMenus();f(b,e)});
D.addEventListener('input',e=>{const t=e.target;
 if(t.id=='q')doSearch(t.value);
 if(t.id=='cq'){S.cf.q=t.value;$('#cres').innerHTML=clipResults()}
 if(t.id=='mq'){S.mf.q=t.value;$('#mres').innerHTML=memberRows()}
 if(t.id=='ntm'){S.tmpl=t.value;$('#dprev').innerHTML=discordPreview(upcoming().find(s=>s.st=='scheduled'))}
 if(t.id=='cfm')$('#cfmb').disabled=t.value!='TroubleCouple';
 if(t.closest('.fld.bad')&&t.value)t.closest('.fld').classList.remove('bad')});
D.addEventListener('change',e=>{const t=e.target;
 if(t.id=='cg'){S.cf.g=t.value;$('#cres').innerHTML=clipResults()}if(t.id=='cs'){S.cf.st=t.value;$('#cres').innerHTML=clipResults()}if(t.id=='co'){S.cf.sort=t.value;$('#cres').innerHTML=clipResults()}
 if(t.id=='cst'){const c=clips.find(x=>x.id==t.dataset.id);c.st=t.value;toast('Clip status updated',c.t+' is now '+t.value);if(S.page=='clips')$('#cres').innerHTML=clipResults();renderNav()}
 if(t.id=='avup'&&t.files?.length)toast('Profile picture updated',t.files[0].name)});
D.addEventListener('keydown',e=>{const t=e.target;if((e.key=='Enter'||e.key==' ')&&t.matches('[tabindex][data-act]')){e.preventDefault();t.click();return}const typing=/INPUT|TEXTAREA|SELECT/.test(D.activeElement.tagName);
 if(e.key=='Escape'){if(layer().innerHTML)closeLayer();closeMenus();$('#app').classList.remove('navopen');if(D.activeElement.id=='q')D.activeElement.blur();return}
 if(D.activeElement.id=='q'&&e.key=='Enter'){const h=$('#m-search .mi');if(h){h.click();$('#q').value='';$('#q').blur();$('#m-search').classList.remove('open')}return}
 if(typing||S.page=='sign-in'||e.metaKey||e.ctrlKey||e.altKey||layer().innerHTML)return;
 if(e.key=='/'){e.preventDefault();$('#q').focus()}else if(e.key=='s'||e.key=='S')streamForm();else if(e.key=='g'||e.key=='G')sessionForm()});
$('#q').addEventListener('focus',e=>e.target.value&&doSearch(e.target.value));
D.addEventListener('submit',e=>e.preventDefault());
addEventListener('hashchange',route);
applyPrefs();route();
}
