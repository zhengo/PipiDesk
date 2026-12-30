"use strict";
const demo={begin:540,lunch:720,back:780,end:1080,dinner:1080,resume:1140,finish:null};
const labels={begin:"上班",lunch:"午休开始",back:"午休结束",end:"正常下班",dinner:"晚餐开始",resume:"加班开始",finish:"加班结束（可留空）"};
const $=id=>document.getElementById(id);
let hours=24, mode="normal", times={...demo}, scene="day", override=false;
const petName=()=>$("name").value.trim() || "小皮";
const fields=()=>mode==="off"?[]:["begin","lunch","back",...(mode==="extra"?["dinner","resume","finish"]:["end"])];
function activeTab(id,key,value) {
  for(const b of $(id).children)b.setAttribute("aria-pressed",String(b.dataset[key]===String(value)));
}
function showScene() {
  const now=new Date(), natural=Day.costume(now.getMonth()+1,now.getDate());
  $("scene").dataset.state=scene;
  $("scene").dataset.costume=scene==="festival"?(natural||"hat"):override?"":natural;
  const nm=petName();
  document.querySelectorAll(".name").forEach(el=>el.textContent=nm);
  $("say").textContent=({day:"起身走两步吧！",nap:"午休时间，眯一会儿～",night:"收工啦，明天见！",festival:"今天的"+nm+"换了新装！"})[scene];
  activeTab("scenes","scene",scene);
}
function switchScene(s){scene=s;override=true;showScene()}
$("scenes").onclick=e=>{if(e.target.dataset.scene)switchScene(e.target.dataset.scene)};
$("pet").onclick=()=>{const keys=["day","nap","night","festival"];switchScene(keys[(keys.indexOf(scene)+1)%keys.length])};
$("name").oninput=showScene;
setInterval(()=>{if(!override)showScene()},60000);
function build() {
  activeTab("modes","mode",mode);activeTab("clocks","hours",hours);
  $("inputs").replaceChildren();
  for(const key of fields()) {
    const time=times[key], hr=Math.floor(time/60);
    const group=document.createElement("label"), row=document.createElement("span");
    group.append(labels[key],row);
    function num(suffix,v) {
      const el=document.createElement("input");
      el.type="text";el.inputMode="numeric";el.maxLength=2;el.id=key+suffix;
      el.setAttribute("aria-label",labels[key]+(suffix==="H"?"小时":"分钟"));
      el.placeholder="—";el.value=time==null?"":Day.pad(v);
      el.onfocus=()=>el.select();
      el.onblur=()=>{if(/^\d$/.test(el.value))el.value="0"+el.value};
      return el;
    }
    if(hours===12){
      const ampm=document.createElement("select");
      ampm.setAttribute("aria-label",labels[key]+"时段");ampm.id=key+"P";
      ampm.add(new Option("上午","am"));ampm.add(new Option("下午","pm"));
      ampm.value=time==null || hr>=12?"pm":"am";row.append(ampm);
    }
    row.append(num("H",hours===12?(hr%12||12):hr),":",num("M",time%60));
    $("inputs").append(group);
  }
  update();
}
function update() {
  const next={...times};
  let error="";
  for(const key of fields()) {
    const h=$(key+"H").value,m=$(key+"M").value;
    next[key]=Day.parse(h,m,$(key+"P")?.value);
    if (next[key]===null && !(key==="finish"&&!h&&!m)) error="请填写正确的小时和分钟。加班结束可同时留空。";
  }
  const items=Day.plan(mode,next);
  if (!items && !error) error="请按先后顺序设置时间。跨夜加班需在次日上班前结束。";
  $("error").textContent=error;$("track").replaceChildren();$("summary").textContent="";
  if(error) return;
  times=next;
  function segment(time,label,type){
    const box=document.createElement("div"),small=document.createElement("small");
    box.className=type;small.textContent=time;
    box.append(small,label);$("track").append(box);
  }
  for (const [minute,label,type] of items) segment(mode==="off"?"休息日":(minute>=1440?"次日 ":"")+Day.display(minute,hours),label,type);
  const manual=mode==="extra" && times.finish===null;
  if(manual)segment("时间待定","手动收工","sleep");
  $("summary").textContent=mode==="off"?"全天暂停工作提醒，仍可叫醒 "+petName()+" 聊天。":manual?"加班结束时间未指定，届时手动收工。":mode==="extra"?"今天按晚餐和加班时间执行，普通日下班时间保留。":"午休和下班后暂停工作提醒。";
}
$("name").addEventListener("input",update);
$("inputs").oninput=update;
$("clocks").onclick=e=>{if(e.target.dataset.hours){hours=Number(e.target.dataset.hours);build()}};
$("modes").onclick=e=>{if(e.target.dataset.mode){mode=e.target.dataset.mode;build()}};
$("reset").onclick=()=>{mode="normal";times={...demo};hours=24;$("name").value="小皮";scene="day";override=false;showScene();build()};
build();showScene();
