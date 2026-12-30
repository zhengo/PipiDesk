"use strict";
// Public summaries only. Never copy free-form notes or evidence into the index.
const fs = require("node:fs");
const path = require("node:path");
const assert = require("node:assert/strict");
const sources = {};
const labels = {
  "F-009": "按延后次数和节日变化的本地关怀提醒",
  "D-008": "按本机日期和当日延后数轮换短句",
  "F-008": "六项健康习惯与工作强度双视图",
  "B-004": "热力图格子宽高不一致",
  "D-007": "按主动回应计算完成率，保留旧日报",
  "F-001": "智能体订阅与独立计费提示",
  "F-002": "原 Dot 的 Slack 私信与气泡回复",
  "F-003": "WorkBuddy 接入与额度评估（仅状态说明）",
  "F-004": "关于页、官网与手动检查更新",
  "F-005": "Windows 安装与回退",
  "F-006": "聊天窗收起后的内存与长期稳定性",
  "F-007": "macOS 接入计划",
  "B-001": "关于页匿名查询受限",
  "B-002": "Slack 投递后可能没有原 Dot 回复",
  "B-003": "旧版长期运行工作集曾超过目标",
  "D-001": "单仓多端，Windows 先发",
  "D-002": "原伙伴限官方授权的指定私信",
  "D-003": "各智能体独立授权与计费",
  "D-004": "节奏记录自愿开启，报告在本机生成",
  "D-005": "官网就绪检查与手动查询更新",
  "D-006": "优先介绍离线陪伴，聊天按需接入",
};
const seen = new Set();
function readTable(key, file, heading, width, project) {
  const lines = fs.readFileSync(path.join(__dirname, file), "utf8").split(/\r?\n/);
  const start = lines.findIndex(line => line.startsWith("| " + heading + " |"));
  assert(start >= 0, file);
  const rows = [];
  for (let i = start + 2; lines[i]?.startsWith("|"); i++) {
    const cells = lines[i].split("|").slice(1, -1).map(s => s.trim());
    assert.equal(cells.length, width, file);
    const row = project(cells);
    assert(row.id && row.title && !seen.has(row.id), "Review public summary for " + row.id);
    seen.add(row.id);
    rows.push(row);
  }
  assert(rows.length, file);
  sources[key] = {path: "docs/" + file, rows};
}
function item(id, platform, status, priority, planned, actual) {
  assert(["Windows", "macOS"].includes(platform));
  assert(["已登记", "已批准", "实现中", "待验收", "已验收", "暂缓/不做"].includes(status));
  const row = {id, title: labels[id], status, platforms: [platform]};
  if (status === "待验收") row.checks = {[platform]: "待验"};
  if (status === "已验收") row.checks = {[platform]: "已验"};
  if (/^P[0-9]$/.test(priority)) row.priority = priority;
  if (/^\d+\.\d+\.\d+$/.test(planned)) row.planned = planned;
  const version = /^(\d+\.\d+\.\d+)(?:\s|$)/.exec(actual);
  if (version && !actual.includes("仅展示状态")) row.actual = version[1];
  return row;
}
readTable("features", "FEATURES.md", "ID", 10, c => item(c[0], c[2], c[6], c[3], c[7], c[8]));
readTable("bugs", "BUGS.md", "ID", 11, c =>
  item(c[0], c[2].split(" ")[0], c[8], c[3].split("/").pop().trim(), "", c[9]));
readTable("decisions", "PRODUCT.md", "编号", 4, ([id]) => ({id, title: labels[id]}));
readTable("releases", "RELEASE.md", "平台与版本", 5, c => {
  const match = c[4].match(/\[(windows\/v(\d+\.\d+\.\d+)) /);
  assert(match && c[0].includes(match[2]) && c[4].includes("/releases/tag/" + match[1] + ")"));
  const date = c[0].match(/\d{4}-\d{2}-\d{2}/);
  const proof = "REL-WIN-" + match[2];
  assert(date && c[0].endsWith(" · " + proof) && proof.length <= 64);
  assert(c[4].includes("(https://github.com/zhengo/PipiDesk/releases/tag/" + match[1] + ")"));
  return {updated: date[0], proof, id: match[1], title: "Windows x64 " + match[2], status: "已发布",
    platforms: ["Windows"], actual: match[2]};
});
assert(Object.keys(labels).every(id => seen.has(id)), "Check missing source rows");
const target = path.join(__dirname, "PROJECTDESK.json");
const json = JSON.stringify({schemaVersion: 1, sources}, null, 2) + "\n";
if (process.argv.includes("--check")) {
  assert.equal(fs.readFileSync(target, "utf8").replace(/\r\n/g, "\n"), json);
} else {
  fs.writeFileSync(target, json);
}
for (const [key, source] of Object.entries(sources)) console.log(key, source.rows.length);
