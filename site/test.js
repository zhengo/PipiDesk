"use strict";
const assert=require("node:assert/strict");
const D=require("./dist/day.js");
const sample={begin:480,lunch:720,back:780,end:1020,dinner:1050,resume:1125,finish:null};
for(let n=0;n<1440;n++){
  const [h,m]=D.display(n,24).split(":");
  assert.equal(D.parse(h,m),n);
  const [p,time]=D.display(n,12).split(" ");
  assert.equal(D.parse(...time.split(":"),p==="上午"?"am":"pm"),n);
}
assert.equal(D.display(0,12),"上午 12:00");
assert.equal(D.display(720,12),"下午 12:00");
assert.equal(D.parse("24","00"),null);
assert.equal(D.parse("00","00","am"),null);
assert.equal(D.parse("11","60"),null);
const ordinary=D.plan("normal",sample),overtime=D.plan("extra",sample);
assert.deepEqual([479,480,719,720,779,780,1020].map(m=>D.stateAt(ordinary,m)),["sleep","work","work","rest","rest","work","sleep"]);
assert.deepEqual([1020,1050,1125].map(m=>D.stateAt(overtime,m)),["work","rest","extra"]);
assert.equal(overtime.length,5);
assert.equal(D.plan("extra",{...sample,finish:60}).at(-1)[0],1500);
assert.equal(D.plan("extra",{...sample,finish:sample.resume}),null);
assert.equal(D.plan("extra",{...sample,finish:500}),null);
assert.equal(D.plan("normal",{...sample,back:710}),null);
assert.equal(D.stateAt(D.plan("off",sample),800),"sleep");
assert.equal(D.costume(1,1),"crown");
assert.equal(D.costume(12,25),"hat");
assert.equal(D.costume(12,26),"");
console.log("PASS: 2880 conversion round trips, time boundaries, intervals, overnight, invalid times and holidays");
