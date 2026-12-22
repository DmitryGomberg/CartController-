"use strict";
/* ===== helpers ===== */
const $ = id => document.getElementById(id);
const T = "plk_control.plk_cart_events";
const store = {
    get(k, d) { try { const v = localStorage.getItem("plk." + k); return v === null ? d : v; } catch (e) { return d; } },
    set(k, v) { try { localStorage.setItem("plk." + k, String(v)); } catch (e) { } }
};
const state = {
    period: store.get("period", "week"), cart: store.get("cart", "all"), mode: store.get("mode", "all"),
    limit: parseInt(store.get("limit", "100"), 10) || 100, auto: store.get("auto", "1") === "1",
    calRange: parseInt(store.get("calRange", "90"), 10) || 90, errOnly: store.get("errOnly", "0") === "1", day: null
};
const PERIOD_DAYS = { day: 1, week: 7, month: 30 };
const PERIOD_LBL = { day: "24 часа", week: "7 дней", month: "30 дней" };
const MONTHS = ["янв", "фев", "мар", "апр", "май", "июн", "июл", "авг", "сен", "окт", "ноя", "дек"];
const DOW = ["Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"];
const pad = n => String(n).padStart(2, "0");
const cap = s => s ? s.charAt(0).toUpperCase() + s.slice(1).toLowerCase() : "";
const num = n => Number(n || 0).toLocaleString("ru-RU");
const esc = s => String(s == null ? "" : s).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const dkey = d => d.getUTCFullYear() + "-" + pad(d.getUTCMonth() + 1) + "-" + pad(d.getUTCDate());
const parseSrv = s => { // "YYYY-MM-DD[ HH:MM:SS]" -> Date in UTC, no timezone shifts
    const m = /^(\d{4})-(\d{2})-(\d{2})(?:[ T](\d{2}):(\d{2}):(\d{2}))?/.exec(String(s));
    return m ? new Date(Date.UTC(+m[1], +m[2] - 1, +m[3], +(m[4] || 0), +(m[5] || 0), +(m[6] || 0))) : null;
};
function ago(sec) {
    if (sec < 0) sec = 0;
    if (sec < 60) return "только что";
    if (sec < 3600) return Math.floor(sec / 60) + " мин назад";
    if (sec < 86400) return Math.floor(sec / 3600) + " ч назад";
    return Math.floor(sec / 86400) + " дн назад";
}
function deltaChip(cur, prev, label) {
    if (!prev) return cur ? '<span class="chip gray">новое</span>' : '';
    const p = Math.round((cur - prev) / prev * 100);
    return '<span class="chip" title="' + esc(label || "") + '">' + (p > 0 ? "+" : p < 0 ? "−" : "") + Math.abs(p) + "%</span>";
}
async function query(sql) {
    const ctl = new AbortController(); const to = setTimeout(() => ctl.abort(), 15000);
    try {
        const r = await fetch("/ch/?query=" + encodeURIComponent(sql + " FORMAT JSONEachRow"), { signal: ctl.signal });
        const txt = await r.text();
        if (!r.ok) throw new Error("HTTP " + r.status + (txt ? ": " + txt.slice(0, 160).replace(/\s+/g, " ") : ""));
        return txt.split("\n").filter(Boolean).map(l => JSON.parse(l));
    } catch (e) {
        throw new Error(e.name === "AbortError" ? "таймаут запроса" : e.message);
    } finally { clearTimeout(to); }
}
function setBlock(id, html) { const e = $(id); if (e) e.innerHTML = html; else console.warn("нет элемента #" + id); }
function failBlock(id, e) { setBlock(id, '<div class="fail"><b>Не удалось загрузить.</b> ' + esc(e && e.message || e) + "</div>"); }

/* ===== filters ===== */
function flt() {
    let s = "";
    if (state.mode === "Hand" || state.mode === "Auto") s += " AND lower(Mode) = '" + state.mode.toLowerCase() + "'";
    const c = parseInt(state.cart, 10);
    if (state.cart !== "all" && Number.isFinite(c)) s += " AND CartId = " + c;
    return s;
}
function periodCond() {
    const d = PERIOD_DAYS[state.period] || 7;
    return d === 1 ? "EventDateTime >= now() - INTERVAL 24 HOUR" : "EventDate >= today() - " + (d - 1);
}
function prevCond() {
    const d = PERIOD_DAYS[state.period] || 7;
    return d === 1 ? "(EventDateTime >= now() - INTERVAL 48 HOUR AND EventDateTime < now() - INTERVAL 24 HOUR)"
        : "(EventDate >= today() - " + (2 * d - 1) + " AND EventDate < today() - " + (d - 1) + ")";
}

/* ===== color scale (quantiles of non-zero values) ===== */
function makeScale(vals) {
    const v = vals.filter(x => x > 0).sort((a, b) => a - b);
    if (!v.length) return () => 0;
    const q = p => v[Math.min(v.length - 1, Math.floor(p * v.length))];
    const t = [q(.25), q(.5), q(.75)];
    return x => x <= 0 ? 0 : x <= t[0] ? 1 : x <= t[1] ? 2 : x <= t[2] ? 3 : 4;
}
const legendHtml = (a, b) => '<div class="legend"><span>' + a + '</span>' + [0, 1, 2, 3, 4].map(l => '<i style="background:var(--l' + l + ')"></i>').join("") + '<span>' + b + '</span></div>';

/* ===== blocks ===== */
let srvNow = null; // Date (UTC fields = server local time)

async function loadNow() {
    const r = await query("SELECT toString(now()) AS n");
    srvNow = parseSrv(r[0].n);
}

async function blockKpi() {
    try {
        const cur = periodCond(), prev = prevCond();
        const rows = await query(
            "SELECT countIf(" + cur + ") AS total, countIf(" + prev + ") AS ptotal, " +
            "countIf(" + cur + " AND lower(EventType)='error') AS err, countIf(" + prev + " AND lower(EventType)='error') AS perr, " +
            "countIf(" + cur + " AND lower(EventType)='reverse') AS rev, countIf(" + prev + " AND lower(EventType)='reverse') AS prev_rev, " +
            "countIf(EventDate = today()) AS today, countIf(EventDate = today() - 1) AS yday " +
            "FROM " + T + " WHERE EventDate >= today() - 60 " + flt());
        const lc = await query("SELECT toString(max(EventDateTime)) AS t, count() AS c FROM " + T + " WHERE lower(EventType) = 'connect'" + flt());
        const r = rows[0] || {};
        const k = (id, lbl, val, chip, foot) => setBlock(id,
            '<div class="lbl"><span>' + lbl + '</span>' + chip + '</div><div class="val">' + val + '</div><div class="foot">' + foot + '</div>');
        const vs = "к предыдущим " + PERIOD_LBL[state.period];
        k("k-total", "Всего событий", num(r.total), deltaChip(+r.total, +r.ptotal, vs), PERIOD_LBL[state.period]);
        k("k-today", "Сегодня", num(r.today), "", "вчера было " + num(r.yday));
        k("k-err", "Ошибки", num(r.err), deltaChip(+r.err, +r.perr, vs), PERIOD_LBL[state.period]);
        k("k-rev", "Переключения реверса", num(r.rev), deltaChip(+r.rev, +r.prev_rev, vs), PERIOD_LBL[state.period]);
        const c = lc[0] || {};
        if (+c.c > 0 && srvNow) {
            const t = parseSrv(c.t);
            setBlock("k-conn", '<div class="lbl"><span>Последнее подключение</span></div><div class="val sm">' + esc(ago((srvNow - t) / 1000)) + '</div><div class="foot">' + esc(c.t) + "</div>");
        } else setBlock("k-conn", '<div class="lbl"><span>Последнее подключение</span></div><div class="val sm">нет данных</div><div class="foot">&nbsp;</div>');
        return true;
    } catch (e) { ["k-total", "k-today", "k-err", "k-rev", "k-conn"].forEach(id => failBlock(id, e)); return false; }
}

async function blockChart() {
    try {
        if (!srvNow) throw new Error("нет серверного времени");
        const isDay = state.period === "day", d = PERIOD_DAYS[state.period];
        let rows, keys = [];
        if (isDay) {
            rows = await query("SELECT formatDateTime(EventDateTime,'%Y-%m-%d %H') AS k, count() AS c FROM " + T +
                " WHERE EventDateTime >= now() - INTERVAL 24 HOUR" + flt() + " GROUP BY k");
            const base = new Date(Date.UTC(srvNow.getUTCFullYear(), srvNow.getUTCMonth(), srvNow.getUTCDate(), srvNow.getUTCHours()));
            for (let i = 23; i >= 0; i--) { const x = new Date(base.getTime() - i * 3600e3); keys.push({ k: dkey(x) + " " + pad(x.getUTCHours()), d: x }); }
        } else {
            rows = await query("SELECT toString(EventDate) AS k, count() AS c FROM " + T + " WHERE EventDate >= today() - " + (d - 1) + flt() + " GROUP BY k");
            const base = new Date(Date.UTC(srvNow.getUTCFullYear(), srvNow.getUTCMonth(), srvNow.getUTCDate()));
            for (let i = d - 1; i >= 0; i--) { const x = new Date(base.getTime() - i * 86400e3); keys.push({ k: dkey(x), d: x }); }
        }
        const m = {}; rows.forEach(r => m[r.k] = +r.c);
        const vals = keys.map(o => m[o.k] || 0);
        const total = vals.reduce((a, b) => a + b, 0);
        if (!total) { setBlock("chart", '<div class="empty">За выбранный период событий нет</div>'); setBlock("chart-sub", ""); return true; }
        const max = Math.max.apply(null, vals);
        const step = Math.pow(10, Math.floor(Math.log10(max))), nice = Math.ceil(max / step * 2) / 2 * step; // красивая верхняя граница
        const ymax = Math.max(nice, max), peak = vals.indexOf(max);
        const lblEvery = isDay ? 3 : (d <= 7 ? 1 : 5);
        const tipOf = (o, v) => isDay ? pad(o.d.getUTCHours()) + ":00 · " + num(v) + " соб."
            : pad(o.d.getUTCDate()) + "." + pad(o.d.getUTCMonth() + 1) + " (" + DOW[(o.d.getUTCDay() + 6) % 7].toLowerCase() + ") · " + num(v) + " соб.";
        const bars = keys.map((o, i) => '<div class="bar' + (i === peak ? " peak" : "") + (vals[i] ? "" : " zero") + '" style="height:' + Math.max(vals[i] / ymax * 100, vals[i] ? 1.5 : 0.8) + '%" data-tip="' + esc(tipOf(o, vals[i])) + '"></div>').join("");
        const xs = keys.map((o, i) => '<span>' + (i % lblEvery === 0 || i === keys.length - 1 && !isDay && d <= 7 ? '<em>' + (isDay ? pad(o.d.getUTCHours()) + ":00" : (d <= 7 ? DOW[(o.d.getUTCDay() + 6) % 7] : pad(o.d.getUTCDate()) + "." + pad(o.d.getUTCMonth() + 1))) + '</em>' : "") + '</span>').join("");
        setBlock("chart",
            '<div class="chart"><div class="yax"><span>' + num(ymax) + '</span><span>' + num(Math.round(ymax / 2)) + '</span><span>0</span></div>' +
            '<div class="plot"><div class="bars">' + bars + '</div><div class="xax">' + xs + '</div></div></div>');
        setBlock("chart-sub", "Всего " + num(total) + " · пик " + num(max) + " · " + PERIOD_LBL[state.period]);
        return true;
    } catch (e) { failBlock("chart", e); return false; }
}

function listBars(rows, keyName, colorFn) {
    const total = rows.reduce((a, r) => a + (+r.c), 0), max = Math.max.apply(null, rows.map(r => +r.c));
    return '<div class="lb">' + rows.map(r =>
        '<div class="row" data-tip="' + esc(r[keyName] || "—") + ' · ' + num(r.c) + ' (' + Math.round((+r.c) / total * 100) + '%)"><span class="nm">' + esc(r[keyName] || "—") +
        '</span><span class="tr"><span class="fl" style="display:block;width:' + Math.max(3, (+r.c) / max * 100) + '%;' + (colorFn ? 'background:' + colorFn(r[keyName]) : '') + '"></span></span><span class="ct">' + num(r.c) + '</span></div>').join("") + '</div>';
}
const TYPE_COLOR = { Zone: "#16171B", Reverse: "#FFD93B", Connect: "#2FA866", Disconnect: "#A9ACB5", Error: "#E5484D", Settings: "#5B7BE0", Weight: "#8A5BE0" };

async function blockTypes() {
    try {
        const rows = await query("SELECT lower(EventType) AS t, count() AS c FROM " + T + " WHERE " + periodCond() + flt() + " GROUP BY t ORDER BY c DESC");
        setBlock("types", rows.length ? listBars(rows.map(r => ({ t: cap(r.t), c: r.c })), "t", k => TYPE_COLOR[k] || "#16171B") : '<div class="empty">Нет данных</div>');
        return true;
    } catch (e) { failBlock("types", e); return false; }
}
async function blockZones() {
    try {
        const rows = await query("SELECT Zone AS z, count() AS c FROM " + T + " WHERE lower(EventType) = 'zone' AND Zone != '' AND " + periodCond() + flt() + " GROUP BY z ORDER BY c DESC LIMIT 10");
        setBlock("zones", rows.length ? listBars(rows, "z") : '<div class="empty">Нет данных</div>');
        return true;
    } catch (e) { failBlock("zones", e); return false; }
}

async function blockCalendar() {
    try {
        if (!srvNow) throw new Error("нет серверного времени");
        const N = state.calRange;
        const rows = await query("SELECT toString(EventDate) AS k, count() AS c, countIf(lower(EventType)='error') AS e FROM " + T +
            " WHERE EventDate >= today() - " + (N - 1) + flt() + " GROUP BY k");
        const m = {}; rows.forEach(r => m[r.k] = { c: +r.c, e: +r.e });
        const today = new Date(Date.UTC(srvNow.getUTCFullYear(), srvNow.getUTCMonth(), srvNow.getUTCDate()));
        const start = new Date(today.getTime() - (N - 1) * 86400e3);
        const sdow = (start.getUTCDay() + 6) % 7;
        const weeks = Math.floor((sdow + N - 1) / 7) + 1;
        const days = [];
        for (let i = 0; i < N; i++) { const d = new Date(start.getTime() + i * 86400e3), k = dkey(d); days.push({ d, k, c: (m[k] || { c: 0 }).c, e: (m[k] || { e: 0 }).e, idx: sdow + i }); }
        const sc = makeScale(days.map(x => x.c));
        const total = days.reduce((a, x) => a + x.c, 0), active = days.filter(x => x.c > 0).length;
        let html = "";
        const marks = []; // подпись месяца стоит над колонкой, где он начинается
        days.forEach((x, i) => { if (i === 0 || x.d.getUTCDate() === 1) marks.push({ col: Math.floor(x.idx / 7), mo: x.d.getUTCMonth() }); });
        if (marks.length > 1 && marks[1].col - marks[0].col < 3) marks.shift(); // обрезанный первый месяц не подписываем
        marks.forEach(mk => { html += '<div class="m" style="grid-row:1;grid-column:' + (mk.col + 2) + ' / span 3">' + MONTHS[mk.mo] + '</div>'; });
        [0, 2, 4].forEach(r => html += '<div class="d" style="grid-row:' + (r + 2) + ';grid-column:1">' + DOW[r] + '</div>');
        days.forEach(x => {
            const col = Math.floor(x.idx / 7), row = x.idx % 7, l = sc(x.c);
            const tip = pad(x.d.getUTCDate()) + " " + MONTHS[x.d.getUTCMonth()] + " " + x.d.getUTCFullYear() + " · " + (x.c ? num(x.c) + " соб." + (x.e ? ", ошибок: " + x.e : "") : "нет событий");
            html += '<button type="button" class="cell l' + l + (state.day === x.k ? " sel" : "") + '" data-day="' + x.k + '" data-tip="' + esc(tip) + '" style="grid-row:' + (row + 2) + ';grid-column:' + (col + 2) + '" aria-label="' + esc(tip) + '"></button>';
        });
        // месяц: квадраты ограниченного размера; 3 месяца: плитки на всю ширину; год: мелкие квадраты на всю ширину
        const cls = N <= 30 ? "" : N <= 100 ? " wide" : "";
        const maxw = N <= 30 ? ";max-width:" + (30 + weeks * (44 + 3)) + "px" : "";
        setBlock("cal",
            '<div class="cal' + cls + '" style="grid-template-columns:30px repeat(' + weeks + ',minmax(0,1fr))' + maxw + '">' + html + '</div>' +
            legendHtml("Меньше", "Больше"));
        setBlock("cal-sub", num(total) + " событий · активных дней: " + active + " из " + N + " · клик по дню фильтрует ленту");
        return true;
    } catch (e) { failBlock("cal", e); return false; }
}

async function blockHeat() {
    try {
        const rows = await query("SELECT toDayOfWeek(EventDate) AS d, toHour(EventDateTime) AS h, count() AS c FROM " + T +
            " WHERE EventDate >= today() - 89" + flt() + " GROUP BY d, h");
        const g = {}; let best = null;
        rows.forEach(r => { g[r.d + "_" + r.h] = +r.c; if (!best || +r.c > best.c) best = { d: +r.d, h: +r.h, c: +r.c }; });
        const sc = makeScale(rows.map(r => +r.c));
        let html = '<div class="heat"><div></div>';
        for (let h = 0; h < 24; h++) html += '<div class="h">' + (h % 3 === 0 ? h : "") + '</div>';
        for (let d = 1; d <= 7; d++) {
            html += '<div class="r">' + DOW[d - 1] + '</div>';
            for (let h = 0; h < 24; h++) {
                const c = g[d + "_" + h] || 0;
                html += '<div class="cell l' + sc(c) + '" data-tip="' + DOW[d - 1] + ', ' + pad(h) + ':00 · ' + (c ? num(c) + " соб." : "нет событий") + '"></div>';
            }
        }
        html += "</div>" + legendHtml("Меньше", "Больше");
        setBlock("heat", rows.length ? html : '<div class="empty">Нет данных</div>');
        setBlock("heat-sub", best ? "Пик: " + DOW[best.d - 1] + ", " + pad(best.h) + ":00 · последние 90 дней" : "День недели × час, последние 90 дней");
        return true;
    } catch (e) { failBlock("heat", e); return false; }
}

async function blockState() {
    try {
        if (!srvNow) throw new Error("нет серверного времени");
        const rows = await query("SELECT toString(EventDateTime) AS t, lower(EventType) AS e, Zone AS z, ReverseState AS r, ErrorMessage AS m FROM " + T +
            " WHERE 1=1" + flt() + " ORDER BY EventDateTime DESC LIMIT 1 BY lower(EventType)");
        if (!rows.length) { setBlock("state", '<div class="empty">Нет данных</div>'); return true; }
        const by = {}; rows.forEach(r => by[r.e] = r);
        const link = [by.connect, by.disconnect].filter(Boolean).sort((a, b) => a.t < b.t ? 1 : -1)[0];
        const online = link && link.e === "connect";
        const when = r => r ? esc(ago((srvNow - parseSrv(r.t)) / 1000)) + "<small>" + esc(r.t) + "</small>" : "—";
        setBlock("state",
            '<div class="big"><span class="dot' + (online ? " on" : "") + '"></span><b>' + (online ? "На связи" : "Нет связи") + '</b></div>' +
            '<dl class="dl">' +
            '<dt>Связь</dt><dd>' + when(link) + '</dd>' +
            '<dt>Реверс</dt><dd>' + (by.reverse ? (by.reverse.r === true || by.reverse.r === 1 || by.reverse.r === "true" ? "РЕВЕРС" : "НОРМ") + "<small>" + esc(by.reverse.t) + "</small>" : "—") + '</dd>' +
            '<dt>Зона</dt><dd>' + (by.zone ? esc(by.zone.z || "—") + "<small>" + esc(by.zone.t) + "</small>" : "—") + '</dd>' +
            '<dt>Ошибка</dt><dd>' + (by.error ? esc(by.error.m || "без текста") + "<small>" + esc(by.error.t) + "</small>" : "нет") + '</dd>' +
            '</dl>');
        return true;
    } catch (e) { failBlock("state", e); return false; }
}

async function blockEvents() {
    try {
        let w = "1=1" + flt();
        if (state.day && /^\d{4}-\d{2}-\d{2}$/.test(state.day)) w += " AND EventDate = '" + state.day + "'";
        if (state.errOnly) w += " AND lower(EventType) = 'error'";
        const rows = await query("SELECT toString(EventDateTime) AS t, CartId AS cart, lower(Mode) AS mode, lower(EventType) AS e, Zone AS z, ReverseState AS r, ErrorMessage AS m, Host AS h FROM " + T +
            " WHERE " + w + " ORDER BY EventDateTime DESC LIMIT " + state.limit);
        if (!rows.length) { setBlock("events", '<div class="empty">Событий нет</div>'); return true; }
        const body = rows.map(r => '<tr' + (r.e === "error" ? ' class="er"' : "") + '><td>' + esc(r.t) + '</td><td>' + esc(r.cart) + '</td><td>' + (r.mode === "hand" ? "Ручной" : r.mode === "auto" ? "Авто" : esc(r.mode)) +
            '</td><td><span class="badge ' + esc(cap(r.e)) + '">' + esc(cap(r.e)) + '</span></td><td>' + esc(r.z || "—") + '</td><td>' + (r.e === "reverse" || r.e === "zone" ? (r.r === true || r.r === 1 || r.r === "true" ? "РЕВЕРС" : "НОРМ") : "—") +
            '</td><td>' + esc(r.h || "—") + '</td><td class="msg">' + esc(r.m || "") + '</td></tr>').join("");
        setBlock("events", '<div class="twrap"><table><thead><tr><th>Время</th><th>Тележка</th><th>Режим</th><th>Событие</th><th>Зона</th><th>Реверс</th><th>Хост</th><th>Сообщение</th></tr></thead><tbody>' + body + '</tbody></table></div>');
        return true;
    } catch (e) { failBlock("events", e); return false; }
}

async function loadCarts() {
    try {
        const rows = await query("SELECT DISTINCT CartId AS c FROM " + T + " ORDER BY c");
        const sel = $("cart"); if (!sel) return;
        sel.innerHTML = '<option value="all">Все тележки</option>' + rows.map(r => '<option value="' + esc(r.c) + '">Тележка ' + esc(r.c) + '</option>').join("");
        if (state.cart !== "all" && !rows.some(r => String(r.c) === String(state.cart))) state.cart = "all";
        sel.value = state.cart;
        if (sel._dd) sel._dd();
    } catch (e) { console.warn("список тележек:", e.message); }
}

/* ===== refresh ===== */
let seq = 0, timer = null;
async function refresh() {
    const my = ++seq;
    const b = $("refresh"); if (b) b.classList.add("spin");
    let ok = [];
    try {
        try { await loadNow(); } catch (e) { srvNow = null; console.warn("now():", e.message); }
        ok = await Promise.all([blockKpi(), blockChart(), blockTypes(), blockZones(), blockCalendar(), blockHeat(), blockState(), blockEvents()]);
        loadCarts();
    } catch (e) { console.error(e); }
    if (my !== seq) return;
    if (b) b.classList.remove("spin");
    const bn = $("banner");
    if (bn) {
        const fails = ok.filter(x => !x).length;
        if (ok.length && fails === ok.length) { bn.textContent = "ClickHouse недоступен — проверьте, что контейнер запущен (docker compose ps). Повторная попытка при следующем обновлении."; bn.classList.add("show"); }
        else bn.classList.remove("show");
    }
    const st = $("stamp"); if (st) st.textContent = "обновлено " + new Date().toLocaleTimeString("ru-RU");
    schedule();
}
function schedule() {
    clearTimeout(timer);
    if (state.auto) timer = setTimeout(refresh, 15000);
}

/* ===== custom dropdowns (поверх нативных <select>, которые остаются источником значения) ===== */
const CHEVRON = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 9l6 6 6-6"/></svg>';
const dds = [];
function closeDds(except) { dds.forEach(d => { if (d.wrap !== except) d.close(); }); }
function enhanceSelect(sel, opts) {
    if (!sel || sel._dd) return;
    const wrap = document.createElement("div"); wrap.className = "dd" + (opts && opts.right ? " right" : "");
    sel.parentNode.insertBefore(wrap, sel); wrap.appendChild(sel);
    sel.classList.add("dd-native"); sel.tabIndex = -1; sel.setAttribute("aria-hidden", "true");
    const btn = document.createElement("button"); btn.type = "button"; btn.className = "pill dd-btn";
    btn.setAttribute("aria-haspopup", "listbox"); btn.setAttribute("aria-expanded", "false");
    if (sel.getAttribute("aria-label")) btn.setAttribute("aria-label", sel.getAttribute("aria-label"));
    const menu = document.createElement("ul"); menu.className = "dd-menu"; menu.setAttribute("role", "listbox"); menu.tabIndex = -1;
    wrap.appendChild(btn); wrap.appendChild(menu);
    let act = -1;
    const items = () => Array.from(menu.children);
    function render() {
        const cur = sel.options[sel.selectedIndex];
        btn.innerHTML = "<span></span>" + CHEVRON; btn.firstChild.textContent = cur ? cur.textContent : "";
        menu.innerHTML = "";
        Array.from(sel.options).forEach((o, i) => {
            const li = document.createElement("li"); li.setAttribute("role", "option"); li.dataset.i = i; li.textContent = o.textContent;
            if (i === sel.selectedIndex) { li.classList.add("sel"); li.setAttribute("aria-selected", "true"); }
            menu.appendChild(li);
        });
    }
    function setAct(i) {
        const li = items(); if (!li.length) return;
        act = Math.max(0, Math.min(li.length - 1, i));
        li.forEach((x, k) => x.classList.toggle("act", k === act));
        li[act].scrollIntoView({ block: "nearest" });
    }
    function open() { closeDds(wrap); wrap.classList.add("open"); btn.setAttribute("aria-expanded", "true"); setAct(sel.selectedIndex); }
    function close() { wrap.classList.remove("open"); btn.setAttribute("aria-expanded", "false"); items().forEach(x => x.classList.remove("act")); }
    function choose(i) {
        if (i !== sel.selectedIndex) { sel.selectedIndex = i; sel.dispatchEvent(new Event("change", { bubbles: true })); }
        render(); close(); btn.focus();
    }
    btn.addEventListener("click", () => wrap.classList.contains("open") ? close() : open());
    btn.addEventListener("keydown", e => {
        const isOpen = wrap.classList.contains("open");
        if (e.key === "ArrowDown" || e.key === "ArrowUp") {
            e.preventDefault(); if (!isOpen) open(); else setAct(act + (e.key === "ArrowDown" ? 1 : -1));
        } else if (e.key === "Home" && isOpen) { e.preventDefault(); setAct(0); }
        else if (e.key === "End" && isOpen) { e.preventDefault(); setAct(items().length - 1); }
        else if ((e.key === "Enter" || e.key === " ") && isOpen) { e.preventDefault(); choose(act); }
        else if (e.key === "Escape" && isOpen) { e.preventDefault(); close(); }
        else if (e.key === "Tab" && isOpen) { close(); }
    });
    menu.addEventListener("mousedown", e => e.preventDefault()); // не терять фокус кнопки
    menu.addEventListener("click", e => { const li = e.target.closest("li"); if (li) choose(+li.dataset.i); });
    menu.addEventListener("mousemove", e => { const li = e.target.closest("li"); if (li && +li.dataset.i !== act) setAct(+li.dataset.i); });
    sel._dd = render; render();
    dds.push({ wrap, close });
}
document.addEventListener("click", e => { if (!e.target.closest(".dd")) closeDds(null); });
function refreshDds() { document.querySelectorAll(".dd select").forEach(s => s._dd && s._dd()); }
function go(id) {
    const t = $(id); if (!t) return;
    const calm = window.matchMedia && matchMedia("(prefers-reduced-motion: reduce)").matches;
    t.scrollIntoView({ behavior: calm ? "auto" : "smooth", block: "start" });
}

/* ===== UI wiring ===== */
function syncUi() {
    document.querySelectorAll("#period button").forEach(b => b.classList.toggle("on", b.dataset.v === state.period));
    document.querySelectorAll("#calrange button").forEach(b => b.classList.toggle("on", +b.dataset.v === state.calRange));
    const set = (id, v) => { const e = $(id); if (e) e.value = v; };
    set("mode", state.mode); set("cart", state.cart); set("limit", String(state.limit));
    refreshDds();
    const a = $("auto"); if (a) a.checked = state.auto;
    const eo = $("erronly"); if (eo) eo.classList.toggle("on", state.errOnly);
    const df = $("dayf"); if (df) { df.classList.toggle("show", !!state.day); df.textContent = state.day ? state.day + "  ✕" : ""; }
}
function init() {
    enhanceSelect($("cart")); enhanceSelect($("mode")); enhanceSelect($("limit"), { right: true });
    document.querySelectorAll("#period button").forEach(b => b.addEventListener("click", () => { state.period = b.dataset.v; store.set("period", state.period); syncUi(); refresh(); }));
    document.querySelectorAll("#calrange button").forEach(b => b.addEventListener("click", () => { state.calRange = +b.dataset.v; store.set("calRange", state.calRange); syncUi(); blockCalendar(); }));
    $("cart").addEventListener("change", e => { state.cart = e.target.value; store.set("cart", state.cart); refresh(); });
    $("mode").addEventListener("change", e => { state.mode = e.target.value; store.set("mode", state.mode); refresh(); });
    $("limit").addEventListener("change", e => { state.limit = parseInt(e.target.value, 10) || 100; store.set("limit", state.limit); blockEvents(); });
    $("auto").addEventListener("change", e => { state.auto = e.target.checked; store.set("auto", state.auto ? "1" : "0"); schedule(); });
    $("refresh").addEventListener("click", refresh);
    $("erronly").addEventListener("click", () => { state.errOnly = !state.errOnly; store.set("errOnly", state.errOnly ? "1" : "0"); syncUi(); blockEvents(); });
    $("dayf").addEventListener("click", () => { state.day = null; syncUi(); blockCalendar(); blockEvents(); });
    $("cal").addEventListener("click", e => {
        const c = e.target.closest("[data-day]"); if (!c) return;
        state.day = state.day === c.dataset.day ? null : c.dataset.day;
        const picked = !!state.day;
        syncUi(); blockCalendar();
        blockEvents().then(() => { if (picked) go("sec-events"); }); // показали выбранный день — ведём к ленте
    });
    document.querySelectorAll(".rail [data-nav]").forEach(b => b.addEventListener("click", () => {
        if (b.dataset.errors) { state.errOnly = true; store.set("errOnly", "1"); syncUi(); blockEvents(); }
        go(b.dataset.nav);
        document.querySelectorAll(".rail [data-nav]").forEach(x => x.classList.toggle("active", x === b));
    }));
    if ("IntersectionObserver" in window) {
        const io = new IntersectionObserver(es => es.forEach(en => {
            if (!en.isIntersecting) return;
            document.querySelectorAll(".rail [data-nav]").forEach(x => x.classList.toggle("active", x.dataset.nav === en.target.id && !x.dataset.errors));
        }), { rootMargin: "-35% 0px -55% 0px" });
        ["sec-overview", "sec-calendar", "sec-events"].map($).filter(Boolean).forEach(s => io.observe(s));
    }
    /* tooltip */
    const tip = $("tip");
    document.addEventListener("mouseover", e => { const t = e.target.closest && e.target.closest("[data-tip]"); if (t) { tip.textContent = t.dataset.tip; tip.classList.add("show"); } });
    document.addEventListener("mousemove", e => { if (tip.classList.contains("show")) { tip.style.left = e.clientX + "px"; tip.style.top = e.clientY + "px"; } });
    document.addEventListener("mouseout", e => { const t = e.target.closest && e.target.closest("[data-tip]"); if (t && !(e.relatedTarget && t.contains(e.relatedTarget))) tip.classList.remove("show"); });
    syncUi();
    refresh();
}
document.addEventListener("DOMContentLoaded", init);