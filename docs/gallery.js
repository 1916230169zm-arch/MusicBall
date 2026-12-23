/* SPDX-License-Identifier: GPL-3.0-only */
"use strict";

const scenes = [
  ["glass","3D","#b2e5ff",
    ["水晶琴诗","水晶の詩","Crystal Verse"],
    ["水晶球滑过透明弧轨，每次落在粉色琴板上，便敲响一个音符。","透明なレールをすべる水晶の玉。ピンクの鍵盤に触れるたび、メロディーが響きます。","Follow a glass marble along curved rails. Each landing on a pink key brings another note to life."]],
  ["neon","3D","#ffb9f1",
    ["霓虹夜曲","ネオンの夜想曲","Neon Nocturne"],
    ["小球穿过暗夜，每次弹起都让琴键留下一道渐隐的霓虹。","暗闇を跳ねる玉のあとを追うように、鍵盤のネオンがゆっくりと消えていきます。","A ball drops through the dark, leaving a fading ribbon of neon on the keys it strikes."]],
  ["piano","3D","#ffd5df",
    ["钢琴雨","ピアノレイン","Piano Rain"],
    ["从低音到高音，一串串彩球落进 88 键的和声里。","低音から高音まで、色とりどりの玉が88鍵のピアノに降り注ぎます。","Streams of colour fall in harmony across an 88-key piano."]],
  ["chimes","3D","#dbceff",
    ["月下风铃","月夜の風鈴","Moonlit Chimes"],
    ["彩珠向上跃起，拨动两排风铃。音符落下，铃身还在轻晃。","舞い上がる玉が二列の風鈴を鳴らします。音が消えたあとも、風鈴は静かに揺れ続けます。","Beads fly up to strike two rows of chimes. Watch them sway after the notes fade."]],
  ["duet","3D","#b5e1ff",
    ["机械双奏","機械仕掛けの二重奏","Mechanical Duet"],
    ["两颗小球在木纹和蓝漆琴键之间穿梭，你来我往地接住节拍。","木目と青い塗装の鍵盤を、二つの玉がリズムを受け渡すように跳ねていきます。","Two marbles trade the beat, bouncing between blue lacquer and wooden keys."]],
  ["orbit","2D","#96fbff",
    ["星环共振","星環の共鳴","Orbital Echo"],
    ["光球在环形琴键间划出一道道弦线，每次撞击都漾出光波。","光の玉が円を横切り、鍵盤にぶつかるたびに光の波紋が広がります。","A glowing ball crosses a ring of keys, sending ripples of light through each chord."]],
  ["starry","2D","#ffc6ee",
    ["星夜彩虹","星空レインボー","Starry Rainbow"],
    ["白球在星空里折返，彩色圆环一圈圈勾勒出旋律的走向。","星空を駆ける白い玉が虹色の輪を残し、メロディーの軌跡を描きます。","Rainbow rings trace the melody as a white ball weaves through a starry sky."]],
  ["glacier","2D","#84ffdf",
    ["冰川极光","氷河のオーロラ","Glacier Aurora"],
    ["跟随清脆的节拍，在冰蓝的极光里寻找下一个落点。","澄んだリズムに耳を澄ませて、氷色のオーロラの中で次の着地点を追いかけてみましょう。","Follow a crisp beat from one landing to the next under an icy aurora."]],
  ["sunset","2D","#ffc9b5",
    ["落日蜜桃","桃色の夕暮れ","Peach Sunset"],
    ["一连串轻快的跳跃，把暖色的音符铺在桃色暮光里。","桃色の夕暮れの中を軽やかに跳ねるたび、あたたかな音色が広がります。","A bright, skipping melody picks out a path through the peach-coloured dusk."]],
  ["starlight","2D","#ffda99",
    ["星芒","星の軌跡","Star Trails"],
    ["紧凑的折返和五角星尾迹，让每一次转向都闪着星光。","小刻みに折り返すたび、きらめく星の軌跡が残ります。","Sharp turns leave a shimmering tail of five-point stars."]]
].map(([id, mode, tint, title, description], index) => ({ id, mode, tint, title, description, index }));

const translations = {
  brand:["音跃","音楽アニメーション","Music visualizer"],
  gallery:["场景试听","シーン試聴","Scene preview"],
  download:["下载音跃","ダウンロード","Download"],
  list:["场景列表","シーン一覧","Scenes"],
  all:["全部","すべて","All"],
  about:["导入 MIDI，或从音视频转写乐谱，生成音乐球动画。从源码构建需自备 FFmpeg。","MIDI の読み込みや音声・動画の採譜で、音楽に合わせて玉が跳ねます。ビルドには FFmpeg が必要です。","Import MIDI or transcribe audio and video to animate each note. Building from source requires FFmpeg."],
  tune:["星屑八音盒","星屑のオルゴール","Stardust Music Box"],
  listen:["开启声音","音をオン","Sound on"],
  pause:["暂停","一時停止","Pause"],
  play:["播放","再生","Play"],
  mute:["静音","ミュート","Mute"],
  audio:["取消静音","ミュート解除","Unmute"],
  volume:["音量","音量","Volume"],
  seek:["播放进度","再生位置","Seek"],
  previous:["上一个场景","前のシーン","Previous scene"],
  forward:["下一个场景","次のシーン","Next scene"],
  fullscreen:["全屏","全画面表示","Fullscreen"],
  save:["下载本段演示","この動画を保存","Save this demo"],
  error:["无法播放，请点 MP4 下载后观看。","再生できません。MP4 を保存してご覧ください。","Playback failed. Use MP4 to save the clip and watch it locally."],
};

const byId = id => document.getElementById(id);
const video = byId("video");
const list = byId("tracks");
const show = document.querySelector(".show");
const language = byId("language");
const pausedByDefault = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
const small = window.matchMedia("(max-width: 1000px)");
const supported = ["zh", "ja", "en"];
const params = new URLSearchParams(location.search);
let savedLanguage;
try { savedLanguage = localStorage.getItem("musicball.lang"); } catch {}
let lang = [params.get("lang"), savedLanguage, navigator.language.split("-")[0], "en"]
  .find(value => supported.includes(value));
const chosen = group => group[supported.indexOf(lang)];
const tr = key => chosen(translations[key]);
let current;
let filter = "all";
let volume = 0.7;
const items = new Map();

function label(id, key = id) {
  byId(id).setAttribute("aria-label", tr(key));
  byId(id).title = tr(key);
}

function updatePlayback() {
  const playing = !video.paused && !video.ended;
  document.body.classList.toggle("playing", playing);
  label("toggle", playing ? "pause" : "play");
  label("overlay", playing ? "pause" : "play");
  byId("toggle").querySelector("use").setAttribute("href", playing ? "#pause" : "#play");
}

function setRange(range, value) {
  range.value = value;
  range.style.setProperty("--progress", (100 * Number(range.value) / range.max) + "%");
}

function updateVolume() {
  const silent = video.muted || video.volume === 0;
  byId("unmute").hidden = !silent;
  byId("audio").querySelector("use").setAttribute("href", silent ? "#silent" : "#sound");
  label("audio", silent ? "audio" : "mute");
  setRange(byId("volume"), silent ? 0 : video.volume * 100);
}

function clock(seconds) {
  const sec = Math.floor(seconds);
  return Math.floor(sec / 60) + ":" + String(sec % 60).padStart(2, "0");
}

function updateTime() {
  const known = Number.isFinite(video.duration) && video.duration > 0;
  const time = known ? video.currentTime : 0;
  byId("elapsed").textContent = clock(time);
  byId("total").textContent = known ? clock(video.duration) : "–:––";
  const seek = byId("seek");
  seek.disabled = !known;
  setRange(seek, known ? 1000 * time / video.duration : 0);
  seek.setAttribute("aria-valuetext", clock(time));
}

function sceneText() {
  const title = chosen(current.title);
  document.title = title + " · MusicBall";
  byId("title").textContent = title;
  byId("description").textContent = chosen(current.description);
  byId("format").textContent = current.mode;
  byId("number").textContent = String(current.index + 1).padStart(2, "0") + " / 10";
  video.setAttribute("aria-label", title + " · " + tr("tune"));
  byId("error").textContent = tr("error");
}

function translate() {
  language.value = lang;
  document.documentElement.lang = lang === "zh" ? "zh-CN" : lang;
  document.querySelector("meta[name=description]").content = tr("about");
  document.querySelectorAll("[data-text]").forEach(el => { el.textContent = tr(el.dataset.text); });
  ["seek","volume","previous","forward","fullscreen","save"].forEach(id => label(id));
  scenes.forEach(s => { items.get(s).querySelector("strong").textContent = chosen(s.title); });
  updatePlayback();
  updateVolume();
  if (current) sceneText();
}

function applyFilter(mode) {
  filter = mode;
  document.querySelectorAll("[data-filter]").forEach(el => el.setAttribute("aria-pressed", String(el.dataset.filter === mode)));
  scenes.forEach(s => { items.get(s).hidden = filter !== "all" && filter !== s.mode; });
}

async function start() {
  try { await video.play(); }
  catch { updatePlayback(); } // Autoplay may be disabled by the viewer.
}

function selectScene(scene, play = true) {
  current = scene;
  if (filter !== "all" && current.mode !== filter) applyFilter("all");
  show.classList.toggle("wide", current.id === "piano");
  document.documentElement.style.setProperty("--tint", current.tint);
  scenes.forEach(s => {
    const el = items.get(s);
    const idx = el.querySelector(".index");
    if (s === scene) {
      el.querySelector("button").setAttribute("aria-current","true");
      idx.innerHTML = "<i></i><i></i><i></i>";
    } else {
      el.querySelector("button").removeAttribute("aria-current");
      idx.textContent = String(s.index + 1).padStart(2, "0");
    }
  });
  sceneText();
  byId("error").hidden = true;
  video.poster = "media/" + scene.id + ".jpg";
  const src = "media/" + scene.id + ".mp4";
  byId("save").href = src;
  video.src = src;
  updateTime();
  if (play) start();
  else updatePlayback();
}

function navigate(scene) {
  if (location.hash !== "#" + scene.id) {
    try { history.pushState(null, "", "#" + scene.id); }
    catch { location.hash = scene.id; }
  }
  selectScene(scene);
}

function skip(step) {
  const visible = scenes.filter(s => filter === "all" || s.mode === filter);
  const pos = visible.indexOf(current);
  navigate(visible[(pos < 0 ? (step > 0 ? 0 : visible.length - 1) : pos + step + visible.length) % visible.length]);
}

function toggleSound() {
  if (video.muted || !video.volume) {
    video.volume = volume;
    video.muted = false;
    if (video.paused) start();
  } else {
    video.muted = true;
  }
  updateVolume();
}

function togglePlay() {
  if (video.paused) start();
  else video.pause();
}

for (const s of scenes) {
  const li = document.createElement("li");
  li.innerHTML = '<button type="button"><span class="index" aria-hidden="true"></span><img alt="" loading="lazy" decoding="async"><strong></strong><small></small></button>';
  li.querySelector("img").src = "media/" + s.id + ".jpg";
  li.querySelector("small").textContent = s.mode;
  li.querySelector("button").addEventListener("click", () => {
    navigate(s);
    if (small.matches) show.scrollIntoView({ block:"start", behavior:pausedByDefault ? "instant" : "smooth" });
  });
  list.append(li);
  items.set(s, li);
}

byId("volume").addEventListener("input", e => {
  const v = Number(e.target.value) / 100;
  if (v) volume = v;
  video.muted = v === 0;
  video.volume = v;
  updateVolume();
});
byId("seek").addEventListener("input", e => {
  if (Number.isFinite(video.duration)) video.currentTime = video.duration * e.target.value / 1000;
  updateTime();
});
byId("previous").addEventListener("click", () => skip(-1));
byId("forward").addEventListener("click", () => skip(1));
byId("overlay").addEventListener("click", togglePlay);
byId("toggle").addEventListener("click", togglePlay);
byId("unmute").addEventListener("click", toggleSound);
byId("audio").addEventListener("click", toggleSound);
byId("fullscreen").addEventListener("click", async () => {
  if (video.requestFullscreen) {
    video.controls = true;
    try { await video.requestFullscreen(); }
    catch { video.controls = false; }
  } else if (video.webkitEnterFullscreen) video.webkitEnterFullscreen();
});
if (!video.requestFullscreen && !video.webkitEnterFullscreen) byId("fullscreen").hidden = true;
document.addEventListener("fullscreenchange", () => { video.controls = document.fullscreenElement === video; });
for (const event of ["pause","play","ended"]) video.addEventListener(event, updatePlayback);
for (const event of ["timeupdate","loadedmetadata","durationchange"]) video.addEventListener(event, updateTime);
video.addEventListener("volumechange", updateVolume);
video.addEventListener("error", () => { byId("error").hidden = false; });
document.querySelectorAll("[data-filter]").forEach(el => {
  el.addEventListener("click", () => applyFilter(el.dataset.filter));
});
language.addEventListener("change", () => {
  lang = language.value;
  try { localStorage.setItem("musicball.lang", lang); } catch {}
  translate();
  const url = new URL(location.href);
  url.searchParams.set("lang", lang);
  try { history.replaceState(null, "", url.href); } catch {}
});

const linkedScene = () => scenes.find(s => "#" + s.id === location.hash) || scenes[0];
window.addEventListener("hashchange", () => {
  const linked = linkedScene();
  if (linked !== current) selectScene(linked, !video.paused);
});
document.addEventListener("keydown", e => {
  if (e.target !== document.body || e.altKey || e.ctrlKey || e.metaKey) return;
  if (e.code === "Space") { e.preventDefault(); togglePlay(); }
  if (e.code === "ArrowLeft") skip(-1);
  if (e.code === "ArrowRight") skip(1);
});

// A fixed star field avoids visual drift while changing the active clip.
let seed = 37;
function random() {
  seed = (Math.imul(seed,1664525) + 1013904223) >>> 0;
  return seed / 4294967296;
}
for (let i = 0; i < 215; i++) {
  const dot = document.createElementNS("http://www.w3.org/2000/svg","circle");
  dot.setAttribute("cx",random()*1500);
  dot.setAttribute("cy",random()*900);
  dot.setAttribute("r",.4+random()*1.1);
  dot.setAttribute("fill","#c9dcff");
  dot.setAttribute("opacity",.15+random()*.65);
  byId("dust").append(dot);
}
video.muted = true;
video.volume = volume;
translate();
selectScene(linkedScene(), !pausedByDefault);
