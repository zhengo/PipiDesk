"use strict";
const Day = (() => {
  const pad = n => String(n).padStart(2, "0");
  function display(min, hours) {
    const h = Math.floor(min / 60) % 24;
    if (hours === 24) return pad(h) + ":" + pad(min % 60);
    return (h < 12 ? "上午 " : "下午 ") + (h % 12 || 12) + ":" + pad(min % 60);
  }
  function parse(h, m, period) {
    if (!/^\d{1,2}$/.test(h) || !/^\d{1,2}$/.test(m) || +m > 59) return null;
    if (period == null) return +h > 23 ? null : +h * 60 + +m;
    if (+h < 1 || +h > 12 || !["am","pm"].includes(period)) return null;
    return (Number(h) % 12 + (period === "pm" ? 12 : 0)) * 60 + +m;
  }
  function plan(mode, t) {
    if (mode === "off") return [[0,"全天休息","sleep"]];
    const end = mode === "extra" ? t.dinner : t.end;
    const order = [t.begin,t.lunch,t.back,end];
    if (mode === "extra") order.push(t.resume);
    if (order.some((n,i)=> !Number.isInteger(n) || n<0 || n>=1440 || (i>0 && n<=order[i-1]))) return null;
    const list = [[t.begin,"上班","work"],[t.lunch,"午休","rest"],[t.back,"下午工作","work"]];
    if (mode === "normal") return list.concat([[end,"下班休息","sleep"]]);
    list.push([end,"晚餐","rest"],[t.resume,"加班","extra"]);
    if (t.finish!=null) {
      if (!Number.isInteger(t.finish) || t.finish<0 || t.finish>=1440 || t.finish===t.resume) return null;
      const next = t.finish<t.resume;
      if (next && t.finish>=t.begin) return null;
      list.push([t.finish+(next?1440:0),"下班休息","sleep"]);
    }
    return list;
  }
  function stateAt(items,min) {
    return items.reduce((s,step)=>min>=step[0]?step[2]:s,"sleep");
  }
  function costume(month,day) {
    if (month===12 && day===25) return "hat";
    if (month===1 && day===1) return "crown";
    return "";
  }
  return {display,parse,plan,stateAt,costume,pad};
})();
if (typeof module!=="undefined") module.exports=Day;
