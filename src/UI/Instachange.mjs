/*
 * Cities: Skylines II UI Module
 *
 * Id: Instachange
 * Author: HydrateFrequently
 * Version: 0.2.2
 * Dependencies:
 */

// The panel beside the asset menu. "Advanced" makes it taller, and there is no second one. Everything shown comes as one text from PanelSystem (src/Mod/Panels.cs), everything
// set goes back through one trigger. It uses the game's own parts, so it looks and scales as the rest of the game. No build step: the game loads this file.

const { createElement: h, Component, Fragment, forwardRef, useState, useEffect, useLayoutEffect, useMemo, useRef } = window.React;
const { bindValue, trigger, useValue } = window["cs2/api"];
const { useLocalization } = window["cs2/l10n"];
const { Scrollable, Tooltip, Button } = window["cs2/ui"];
const { getModule } = window["cs2/modding"];

const OPTIONS = "game-ui/game/components/tool-options/";
const { Section } = parts(OPTIONS + "mouse-tool-options/mouse-tool-options.tsx", "Section");
const { ToolButton, StepToolButton } = parts(OPTIONS + "tool-button/tool-button.tsx", "ToolButton", "StepToolButton");
const { Slider } = parts("game-ui/common/input/slider/slider.tsx", "Slider");
const { TextInput } = parts("game-ui/common/input/text/text-input.tsx", "TextInput");
const { Checkbox } = parts("game-ui/common/input/toggle/checkbox/checkbox.tsx", "Checkbox");
const { AutoNavigationScope } = parts("game-ui/common/focus/auto-navigation-scope.tsx", "AutoNavigationScope");
const { activeTool$ } = window["cs2/bindings"].tool, options = getModule(OPTIONS + "tool-options-panel.module.scss", "classes");
const DATA = "game-ui/game/data-binding/";
const field = getModule(OPTIONS + "mouse-tool-options/mouse-tool-options.module.scss", "classes");

const UP = "Media/Glyphs/ThickStrokeArrowUp.svg", DOWN = "Media/Glyphs/ThickStrokeArrowDown.svg", LEFT = "Media/Glyphs/ThickStrokeArrowLeft.svg", RIGHT = "Media/Glyphs/ThickStrokeArrowRight.svg";
const LOCK = "Media/Glyphs/Lock.svg", OPEN = "Media/Glyphs/OpenLock.svg", TURN = "Media/Glyphs/ArrowCircular.svg", MONEY = "Media/Game/Icons/Money.svg";
const icon = name => `coui://ui-mods/instachange/${name}.svg`;

const state$ = bindValue("instachange", "state", "{}"), step$ = bindValue("tool", "elevationStep", 10);
const set = (name, value) => trigger("instachange", "set", name, Number(value));
/** For everything that one click changes: the second click of a double one doesn't count. Sliders and hovering use set. */
const click = (name, value) => trigger("instachange", "click", name, Number(value));

function parts(path, ...names) { return Object.fromEntries(names.map(n => [n, getModule(path, n)])); }

/** What the tool says. A text that can't be read counts as nothing said: the game asks for it in places where an error would take its whole interface away. */
const read = text => { try { return JSON.parse(text || "{}") || {}; } catch (e) { return {}; } };

/** The same for the panel, or null while another tool is active. */
function useTool() {
    const text = useValue(state$);
    return useMemo(() => { const s = read(text); return s.rows ? s : null; }, [text]);
}

/** What the tool says that cleans up, or null while another one is active. */
function useClean() {
    const text = useValue(state$);
    return useMemo(() => read(text).clean || null, [text]);
}

function useTexts() {
    const { translate } = useLocalization();
    return useMemo(() => {
        const of = kind => (id, args) => { let t = translate(`Instachange.${kind}[${id}]`, id) || id; for (const k in args || {}) t = t.replace(`{${k}}`, args[k]); return t; };
        return { t: of("TEXT"), setting: of("SETTING"), about: of("ABOUT"), preset: of("PRESET") };
    }, [translate]);
}

const number = v => String(v).replace(/\B(?=(\d{3})+(?!\d))/g, "\u2009");
const radius = (t, v) => Math.abs(v) < 0.1 ? t("STRAIGHT") : `${number(Math.round(100 / Math.abs(v)) * 10)} m`;
const says = (row, v) => row.text ? row.text(v) : shown({ ...row, value: Math.round(v * 10) / 10 });
const shown = r => r.name === "corners" ? String(r.value + 1) : r.unit === "°" ? `${r.value}°` : r.unit ? `${r.value} ${r.unit}` : String(r.value);

// ---- the place of the panel ----

const above = (e, name) => { while (e && !String(e.className).includes(name)) e = e.parentElement; return e; };

/** The game puts this panel beside the asset menu. It goes to the left edge of the screen from there, or beside the game's own info views when they are open at that edge. */
function useEdge() {
    const ref = useRef(null);
    useLayoutEffect(() => {
        const panel = above(ref.current, "tool-options-panel_"), column = above(panel, "tool-side-column_"); if (!panel || !column) return;
        const place = () => {
            const at = column.getBoundingClientRect(), edge = column.parentElement.getBoundingClientRect().left; let left = edge;
            for (const e of document.querySelectorAll('[class*="infoview-menu_"], [class*="active-infoview-panel_"]')) { const b = e.getBoundingClientRect(); if (b.width > 0 && b.height > 0 && b.left < edge + at.width) left = Math.max(left, b.right + (at.width / 380) * 6); }
            const by = `${Math.round(Math.min(left, at.left) - at.left)}px`; if (panel.style.left !== by) panel.style.left = by; panel.style.width = `${Math.round((at.width * 6) / 7)}px`;
        };
        place(); const id = setInterval(place, 250); window.addEventListener("resize", place);
        return () => { clearInterval(id); window.removeEventListener("resize", place); panel.style.left = panel.style.width = ""; }; // other tools use the same panel
    }, []);
    return ref;
}

// ---- parts ----

/** A line as in the game's own tool options. The scope lets a gamepad go from button to button. */
const Line = ({ title, children }) => h(Section, { title: h("div", { className: "instachange-label" }, title) }, h(AutoNavigationScope, null, children));

/** Two arrows with the value between them, as the game's own number fields. onType: a click on the value makes it a field to type in, as beside a slider, and raw is what stands in it. onRun: an arrow that is held runs on, as beside a slider. */
function Stepper({ value, less, more, onLess, onMore, lessTip, moreTip, tip, lessOff, moreOff, dim, raw, onType, onRun }) {
    const down = useRun(lessOff, () => onRun && onRun(-1), onLess), up = useRun(moreOff, () => onRun && onRun(1), onMore), box = `${field.numberField} instachange-value`;
    const arrow = (run, on, button) => onRun ? h("div", { ...run.held, className: "instachange-arrow" }, h(ToolButton, { ...button, onSelect: run.click })) : h(ToolButton, { ...button, onSelect: on });
    return h(Fragment, null,
        arrow(down, onLess, { className: field.startButton, src: less || DOWN, tooltip: lessTip, disabled: lessOff }),
        onType ? h(Field, { text: value, raw, box, tooltip: tip, onType }) : h(Tooltip, { tooltip: tip }, h("div", { className: box + (dim ? " instachange-dim" : "") }, value)),
        arrow(up, onMore, { className: field.endButton, src: more || UP, tooltip: moreTip, disabled: moreOff }));
}

/**
 * Raises or lowers the whole interchange, with the parts of the game's own Elevation row: its keys, its step sizes and its sounds. The step is the game's own too, so it is the same here as for roads.
 * A key counts each time it is pressed. Only of two clicks in a row the second one doesn't.
 */
function Elevation({ s, texts, mouse }) {
    const { t } = texts, step = useValue(step$), go = up => () => { (mouse.current ? click : set)("elevation", up); mouse.current = false; };
    const button = (up, shortcut, sound, end) => h(ToolButton, { className: up ? field.endButton : field.startButton, src: up ? UP : DOWN, tooltip: t(up ? "RAISE" : "LOWER"), shortcut, selectSound: sound, disabled: end, onSelect: go(up) });
    return h(Line, { title: t("ELEVATION") },
        button(0, "Decrease Elevation", "decrease-elevation", s.elevation <= s.lowest),
        h(Tooltip, { tooltip: t("ELEVATION_HINT") }, h("div", { className: `${field.numberField} instachange-value` }, `${String(s.elevation).replace("-", "\u2212")} m`)),
        button(1, "Increase Elevation", "increase-elevation", s.elevation >= s.highest),
        h(StepToolButton, { tooltip: t("STEP"), values: STEPS, selectedValue: step, onSelect: v => trigger("tool", "setElevationStep", v) }));
}
const STEPS = [10, 5, 2.5, 1.25];

/** The value of a slider while it moves, and what to call when it does. The tool answers some frames later: until then the slider stays where it was put. */
function useSlide(value, step, onSet) {
    const [held, hold] = useState(null), timer = useRef(0);
    useEffect(() => { if (held === null) return; const id = setTimeout(() => hold(null), 700); return () => clearTimeout(id); }, [held]);
    useEffect(() => () => clearTimeout(timer.current), []);
    const slide = v => { v = Math.round(v / step) * step; hold(v); clearTimeout(timer.current); timer.current = setTimeout(() => onSet(v), 80); };
    return [held === null ? value : held, slide, held !== null];
}

const toggle = (texts, s, name, src, tip) => h(ToolButton, { key: name, src, selected: s[name], multiSelect: true, tooltip: texts.t(tip || name), onSelect: () => click(name, s[name] ? 0 : 1) });

/** The settings of the tile that cleans up traffic rules. */
function Clean() { const s = useClean(); return s && h(CleanPanel, { s }); }

function CleanPanel({ s }) {
    const texts = useTexts(), edge = useEdge();
    const { t } = texts, busy = s.stage !== null, says = busy ? [t(s.stage) + (s.percent > 0 ? ` ${s.percent}%` : "")] : s.result === "CLEAN_DONE" ? [t("CLEAN_DONE", { N: s.cleaned }), s.kept > 0 && t("CLEAN_KEPT", { N: s.kept }), s.missed > 0 && t("CLEAN_MISSED", { N: s.missed })] : [s.result && t(s.result)];
    return h("div", { ref: edge, className: "instachange-lines" },
        h(Line, { title: t("TRAFFIC") }, toggle(texts, s, "tidy", icon("tidy"), "TIDY_HINT"), toggle(texts, s, "realistic", icon("realistic"), "REALISTIC_HINT")),
        h(Line, { title: t("CLEAN_CITY") }, h(ToolButton, { src: icon("whole-city"), disabled: busy, tooltip: t("CLEAN_CITY_HINT"), onSelect: () => click("city", 1) })),
        h("div", { className: "instachange-result" }, says.filter(Boolean).map((x, i) => h("div", { key: i }, x))));
}

// ---- settings ----

/** Two small tabs on the slider: how far this setting can go while the others stay. Faint while that is worked out again. */
function Marks({ row }) {
    if (row.from === undefined || row.most <= row.least) return null;
    const at = v => ({ left: `${100 * Math.max(0, Math.min(1, (v - row.least) / (row.most - row.least)))}%` });
    return h("div", { className: "instachange-marks" + (row.fresh ? "" : " instachange-old") }, h("div", { className: "instachange-mark", style: at(row.from) }), h("div", { className: "instachange-mark", style: at(row.to) }));
}

/** A button that runs on while it is held. held: for the element around it. click: what the button calls. */
function useRun(off, onRun, onSelect) {
    const now = useRef({}), ran = useRef(false), frame = useRef(0); now.current = { off, onRun };
    const stop = () => { cancelAnimationFrame(frame.current); frame.current = 0; };
    useEffect(() => { window.addEventListener("mouseup", stop); window.addEventListener("blur", stop); return () => { stop(); window.removeEventListener("mouseup", stop); window.removeEventListener("blur", stop); }; }, []);
    // Held for half a second it runs on. It counts frames too: on a slow computer a short click may last longer than that, until the game sees that the button is up.
    const start = e => {
        if (e.button) return; stop(); ran.current = false; let next = Date.now() + kHold, frames = 0;
        const tick = () => { if (now.current.off) return stop(); frame.current = requestAnimationFrame(tick); if (++frames < kFrames || Date.now() < next) return; next = Date.now() + kAgain; ran.current = true; now.current.onRun(); };
        frame.current = requestAnimationFrame(tick);
    };
    // The game reports a click when the button comes up. After a run that is no step of its own.
    return { held: { onMouseDown: start, onMouseLeave: stop }, click: () => { if (ran.current) ran.current = false; else onSelect(); } };
}

/** One step less or more: a slider is too short for an exact value. */
function Nudge({ sign, off, onSelect, onRun }) {
    const run = useRun(off, onRun, onSelect);
    return h("div", run.held, h(Button, { variant: "flat", className: "instachange-nudge", disabled: off, onSelect: run.click }, sign));
}
const kHold = 500, kAgain = 200, kFrames = 4;

/** A number that was typed, or null when it is none: with a comma or a point, and whatever unit stands behind it. */
export function typed(text) { const m = /[-\u2212]?\d+(?:\.\d+)?|[-\u2212]?\.\d+/.exec(String(text).replace(/(\d)[\s\u2009](?=\d{3}(?!\d))/g, "$1").replace(",", ".")); return m ? Number(m[0].replace("\u2212", "-")) : null; }

/**
 * The number beside a slider. A click makes it a field to type in (owner, 28 December 2026: "Makes it faster for a power user by directly inputing the right number"). Enter takes what was typed, with one search. Esc, or a click
 * elsewhere, leaves all as it was. It is as wide and high as the number, so nothing moves. mark: "bad" for a number that doesn't fit, "way" for one that is in the way of it.
 * box: the look of the box where it is not a slider's.
 */
function Field({ text, raw, dim, mark, tooltip, onType, box }) {
    const [held, hold] = useState(null), ref = useRef(null), last = useRef(""), open = held !== null;
    useLayoutEffect(() => { const e = ref.current; if (!open || !e) return; e.focus && e.focus(); e.setSelectionRange && e.setSelectionRange(0, last.current.length); }, [open]);
    const className = (box || "instachange-number") + (dim && !mark ? " instachange-dim" : "") + (mark ? " instachange-" + mark : "");
    if (!onType) return h("div", { className }, text);
    const change = e => { last.current = e.target.value; hold(e.target.value); };
    // The game's field lets go of the focus first and tells of the key after that, so what was typed is kept beside it.
    const key = e => { if (e.keyCode !== 13) return; const v = typed(last.current); if (v !== null && last.current !== raw) onType(v); };
    return open
        ? h(TextInput, { ref, className: className + " instachange-typing", value: held, maxLength: 8, onChange: change, onBlur: () => hold(null), onKeyDown: key })
        : h(Tooltip, { tooltip }, h("div", { className: className + " instachange-typed", onClick: () => { last.current = raw; hold(raw); } }, text));
}

/** One size: its slider with a step to each side, its value, and a lock that says who chose it. off: the place under the pointer decides it. The row stays, so that nothing below it jumps. */
function SizeRow({ row, texts, name, about, onSet, onFree, auto, off, picture, last }) {
    const [value, send, moving] = useSlide(row.value, row.step, onSet || (x => set("fix:" + row.name, x)));
    const put = v => { v = Math.round(v * 1000) / 1000; if (onSet) onSet(v, click); else click("fix:" + row.name, v); };
    const less = Math.max(row.least, (Math.ceil(value / row.step - 1e-6) - 1) * row.step), more = Math.min(row.most, (Math.floor(value / row.step + 1e-6) + 1) * row.step);
    const fixed = row.fixed || moving, title = name || texts.setting(row.name);
    // The tool shows on the map what this setting changes, while the pointer is on it or it is being moved. Not for a pointer that only passes.
    const [over, point] = useState(false), shows = over || moving;
    useEffect(() => { if (!shows || row.silent) return; let sent = false; const id = setTimeout(() => { sent = true; set("point:" + row.name, 1); }, 80); return () => { clearTimeout(id); if (sent) set("point:" + row.name, 0); }; }, [shows, row.name]);
    return h("div", { className: "instachange-row" + (off ? " instachange-off" : ""), onMouseEnter: () => point(true), onMouseLeave: () => point(false) },
        h(Tooltip, { tooltip: [about || texts.about(row.name), row.fresh && texts.t("REACH", { A: shown({ ...row, value: row.from }), B: shown({ ...row, value: row.to }) })].filter(Boolean).join(" ") }, h("div", { className: "instachange-name" + (picture ? " instachange-pictured" : "") }, title, picture && picture(value))),
        row.toggle
            ? h("div", { className: "instachange-slider instachange-tick" }, h(Checkbox, { className: "instachange-box", checked: value > 0.5, onChange: v => put(v ? 1 : 0) }))
            : h(Fragment, null, h(Nudge, { sign: "\u2212", off: value <= row.least, onSelect: () => put(less), onRun: () => send(less) }),
                h("div", { className: "instachange-slider instachange-narrow" }, h(Marks, { row }), h(Slider, { className: "instachange-bar", value, start: row.least, end: row.most, onChange: send })),
                h(Nudge, { sign: "+", off: value >= row.most, onSelect: () => put(more), onRun: () => send(more) })),
        h(Field, { text: row.toggle ? "" : says(row, row.asked !== undefined && !moving ? row.asked : value), raw: row.raw ? row.raw(value) : String(Math.round(value * 10) / 10), dim: !fixed, mark: moving ? "" : row.mark, tooltip: texts.t("TYPE"), onType: !row.toggle && !row.words && (v => set("type:" + row.name, row.of ? row.of(v) : v)) }),
        last ? last : onSet && !onFree ? h("div", { className: "instachange-lock" })
            : h(Tooltip, { tooltip: texts.t(row.fixed ? "FIXED" : auto ? "FREE" : "HELD") }, h("div", { className: "instachange-lock" }, h(Button, { variant: "icon", tinted: true, src: row.fixed ? LOCK : OPEN, className: "instachange-lock-button" + (row.fixed ? " instachange-on" : ""), onSelect: () => onFree ? (row.fixed ? onFree() : onSet(row.value, click)) : click((row.fixed ? "free:" : "fix:") + row.name, row.value) }))));
}

/** A check box with its name behind it, for two in one row. */
function Tick({ on, name, about, onSet }) {
    return h(Tooltip, { tooltip: about }, h("div", { className: "instachange-half" }, h(Checkbox, { className: "instachange-box", checked: on, onChange: v => onSet(v ? 1 : 0) }), h("div", { className: "instachange-half-name" }, name)));
}

/** The classic variations of this interchange: one click shapes it so. The one that it is now is lit. mirror: how the icons are turned when it is flipped or traffic drives on the left, see Preset.Mirror. */
function Squares({ s, texts }) {
    const all = s.presets, square = (x, i) => h(Tooltip, { key: s.type + i, tooltip: x.off ? `${texts.preset(x.name)}: ${texts.t(x.square ? "NEARLY_SQUARE" : "PRESET_OFF")}` : texts.preset(x.name) }, h("div", { className: "instachange-square" },
        h(Button, { variant: "flat", className: "instachange-square-button" + (x.on ? " instachange-on" : "") + (x.off ? " instachange-off" : ""), onSelect: () => click("preset", i) }, h("img", { src: icon(x.icon), className: s.mirror ? "instachange-mirror-" + s.mirror : "" }))));
    return h("div", { className: "instachange-squares" + (all.length > 7 ? " instachange-squares-most" : all.length > 6 ? " instachange-squares-many" : "") }, h(Title, null, texts.t("presets")), h("div", { className: "instachange-squares-row" }, all.map(square)));
}

/** Its title stands in the line above it (owner, 27 December 2026). */
function Title({ children }) { return h("div", { className: "instachange-title" }, h("div", { className: "instachange-rule instachange-short" }), children, h("div", { className: "instachange-rule" })); }
function Group({ title, children }) { return h("div", { className: "instachange-part" }, title && h(Title, null, title), children); }

/** What the panel calls a number. `Named` in Panels.cs says the same beside the pointer. */
function called(s, texts, name) {
    const road = s.joins === "road", end = s.joins === "end", { t } = texts;
    switch (name) {
        case "size": return t("SIZE"); case "gap": return t("GAP"); case "angle": return t("ANGLE"); case "spokes": return t("SPOKES"); case "roadLanes": return t("ROAD_LANES"); case "highway": return t("HIGHWAY"); case "lanes": return t(s.onAvenue ? "AVENUE_LANES" : "LANES");
        case "bend": return t(road ? "BEND_HIGHWAY" : end ? "BEND_THROUGH" : "BEND_FIRST"); case "secondBend": return t(road ? "BEND_ROAD" : end ? "BEND_ENDING" : "BEND_SECOND"); default: return texts.setting(name);
    }
}

function Status({ s, texts }) {
    const { t } = texts;
    if (s.bulldozer) return h(Scrollable, { className: "instachange-status", vertical: true, trackVisibility: "scrollable" }, h("div", { className: "instachange-says-all" }, h("div", { className: "instachange-says" }, t("BULLDOZER")), h("div", { className: "instachange-why" }, t("BULLDOZER_BACK"))));
    const p = s.plan, value = (name, v) => name === "bend" || name === "secondBend" ? radius(t, v) : name === "size" || name === "gap" ? `${number(Math.round(v))} m` : name === "angle" ? `${Math.round(v * 10) / 10}°` : says(s.rows.find(r => r.name === name) || {}, v), word = x => isNaN(x) ? texts.setting(x) : x; // a number, or a setting's name
    const [kind, text] = s.over ? ["bad", t(`OVER_${s.over}`)] : s.near && s.ready ? ["good", t(p && !p.clear ? "POSSIBLE" : "NEAR_READY")] : s.refused === "no_fit" && s.sized ? ["bad", t("SIZE_HOLDS")] : s.refused === "no_fit" && s.others ? ["bad", t("HOLDS")] : s.refused ? ["bad", s.missing > 0 ? t("MISSING", { N: s.missing }) : t(s.refused)] : s.place === "built" ? [s.done === "UNDO_NOT" ? "bad" : "good", t(s.done || "BUILT")] : s.place === "none" ? ["", t("POINT")] : s.searching ? ["", t(p ? "BETTER" : "SEARCHING")] : s.ready && s.size?.missed ? ["", t("NO_SIZE", { A: number(s.size.missed) })] : s.ready ? ["good", t(s.placed ? "READY" : "PIN")] : ["", ""];
    const advised = s.advice && !s.ready && !(s.ways || []).length; // it says what to do, so the general line and what the red lines are can wait: there is room for four short lines
    const wrong = s.wrong && s.wrong.name !== undefined && s.wrong, ways = (s.ways || []).length > 0 && !s.over;
    // What is known about the number that doesn't fit: the nearest one that does, and that others are in the way.
    const help = wrong && !s.over && [wrong.busy && !ways && wrong.nearest === undefined ? t("LOOKING") : null, wrong.least !== undefined ? t("RANGE", { A: value(wrong.name, wrong.least), B: value(wrong.name, wrong.most) }) : wrong.name && wrong.nearest !== undefined && !wrong.busy && t("NEAREST", { A: value(wrong.name, wrong.nearest) }),
        ways && ((or, one) => t((one ? "WAY" : "WAYS") + (or ? "" : "_ONLY"), { A: one && called(s, texts, s.ways[0]) }))(wrong.name && wrong.nearest !== undefined && !wrong.busy, s.ways.length === 1 && called(s, texts, s.ways[0]).length <= 16)].filter(Boolean).map(x => h("div", { key: x, className: "instachange-why" }, x));
    const missing = wrong && (wrong.missing || !wrong.typed && s.missing), why = wrong && (wrong.why || !wrong.typed && s.refused);
    if (wrong && wrong.name && !s.over) return h(Scrollable, { className: "instachange-status", vertical: true, trackVisibility: "scrollable" }, h("div", { className: "instachange-says-all instachange-one-line" },
        h("div", { className: "instachange-says bad" }, called(s, texts, wrong.name)), why && h("div", { className: "instachange-why" }, missing > 0 ? t("MISSING", { N: missing }) : t(why)), help));
    const what = [s.found, s.mixed && t("MIXED")].filter(Boolean).join(", ");
    return h(Scrollable, { className: "instachange-status", vertical: true, trackVisibility: "scrollable" }, h("div", { className: "instachange-says-all" },
        h("div", { className: "instachange-first" }, what && h("div", { className: "instachange-found" }, what), h("div", { className: "instachange-says " + kind }, text)),
        s.ended && h("div", { className: "instachange-warn" }, t(s.ended)), // why the slider stands still
        s.overLocked ? h("div", { className: "instachange-why" }, t("DO_OVER", { A: texts.setting(s.over) })) : advised && h("div", { className: "instachange-why" }, t(s.advice, { A: word(s.a), B: word(s.b) })),
        help, !advised && !(help && help.length) && s.near && s.placed && !s.ready && !s.over && h("div", { className: "instachange-why" }, t("NEAR")),
        s.place === "built" && s.lost > 0 && h("div", { className: "instachange-warn" }, t("UNDO_LOST", { N: s.lost })),
        !advised && s.past && h("div", { className: "instachange-why" }, t("PAST")),
        p && (s.ready || s.over || !s.near) && p.cautions.filter(c => !s.over || c.limit !== s.over).map(c => h("div", { key: c.text + c.limit, className: c.limit ? "instachange-says bad" : "instachange-warn" }, t(c.text))), p && p.zoned > 0 && h("div", { className: "instachange-warn" }, t("ZONED", { N: p.zoned }))));
}

const COLOURS = ["", "instachange-beyond", "instachange-says bad"];

/** A number that is always there: white as usual, yellow beyond that, red where it can't be built. */
function Fact({ v, texts }) {
    const { t } = texts, with_ = x => `${number(x)} ${v.unit}`;
    return h(Tooltip, { tooltip: t(v.text === "BEND" ? "USUAL_LEAST" : "USUAL_MOST", { NAME: texts.setting(v.setting), A: with_(v.usual), B: with_(v.most) }) },
        h("div", { className: "instachange-fact" }, h("div", { className: "instachange-fact-name" }, t(v.text)), h("div", { className: COLOURS[v.state] }, with_(v.value))));
}

/** All rows of the panel are equally high (owner, 27 December 2026), and so many have room without the other settings of Advanced. As in Instachange.css. */
const kRows = 14;

/** The settings of the solver that belong to the highways and their crossing (owner, 27 December 2026). All others belong to the ramps, with the junctions and rings that they lead to. */
const HIGHWAYS = new Set(["arms", "spread", "road_over", "cross_angle", "leg_length", "leg_to_ground", "leg_radius", "highway_slope", "road_slope", "clearance", "clearance_existing", "max_cutting", "longest_span", "pillar_gap"]);

/** Parts of the list that are the same for every type. A square leaves them alone. */
const GENERAL = new Set(["legs", "slopes", "limits"]);

/** The numbers of the place: they stand on the first tab too. */
const PLACE = new Set(["spokes", "highway", "lanes", "roadLanes", "angle", "bend", "secondBend", "gap"]);

/** A curve is typed as its radius, to the side that it has. 0 makes it straight. */
const curved = v => ({ raw: x => Math.abs(x) < 0.1 ? "0" : String(Math.round(100 / Math.abs(x)) * 10), of: r => Math.abs(r) < 1 ? 0 : (r < 0 || v < 0 ? -1 : 1) * 1000 / Math.abs(r) });

/** The tab that is open, for as long as the game runs. */
let opened = "HIGHWAYS";

function Settings() { const s = useTool(); return s && h(Panel, { s }); }

/**
 * The one panel. The numbers of the plan stand beside the buttons at the bottom, two in a row (owner, 27 December 2026). It has one size for Simple and one for Advanced, whatever comes and goes in it: the lines of text have a fixed place, and the settings scroll in theirs.
 * All settings stand together: Advanced puts the others below those of Simple, so the buttons above them move up (owner, 27 December 2026). What counts for the whole interchange is always there; below it, two tabs share the rest, one for the highways and one for the ramps
 * (owner, 27 December 2026). As many settings of the open tab as have room stand below the tabs, the most used first, and the others follow in Advanced. A dot on the other tab says that the advice speaks of a setting there.
 */
function Panel({ s }) {
    const mouse = useRef(false), [tab, open] = useState(opened), show = name => { opened = name; open(name); };
    const texts = useTexts(), edge = useEdge(), { t } = texts, p = s.plan, sides = s.place === "highway" || s.place === "ends", crossing = s.place === "crossing", fixed = crossing || s.place === "joined", turns = v => () => click("rotation", s.rotation + v);
    const own = (name, least, most, step, unit, value) => ({ name, least, most, step, unit, value, fixed: true });
    // The boxes of a number that doesn't fit and of those in its way. What was typed stays in its field until something else changes.
    const wrong = s.wrong, ways = s.ways || [], boxed = row => wrong && wrong.name === row.name ? { ...row, mark: "bad", asked: wrong.typed ? wrong.value : undefined } : ways.includes(row.name) ? { ...row, mark: "way" } : row;
    const line = (row, name, about, off) => h(SizeRow, { key: row.name, row: boxed(row), texts, name, about, off, onSet: (v, by = set) => by(row.name, v) });
    // It says which highway, and a number would look like how many lanes (owner, 28 December 2026).
    const sized = row => h(SizeRow, { key: s.type + row.name, row: boxed(row.name === "lane_drop" ? { ...row, words: true, text: v => t(`DROP_${Math.round(v)}`) } : row), texts, auto: s.auto, off: row.idle });
    const many = s.many; // legs instead of two roads, with angles of their own
    // Bends come as 1 / km and are shown as a radius.
    const bend = (name, has, title) => !many && line({ ...own(name, -s.mostBend, s.mostBend, 0.05, "", s[name]), ...curved(s[name]), text: v => s[name + "Split"] && v === s[name] ? t("BEND_SPLIT") : radius(t, v) }, title, t("BEND_HINT"), !has);
    const bends = [bend("bend", s.hasBend, called(s, texts, "bend")), bend("secondBend", s.hasSecondBend, called(s, texts, "secondBend"))].filter(Boolean);
    const others = s.others; // its button takes the place of the numbers
    const other = s.advanced ? "SIMPLE" : "ADVANCED"; // the button names what it leads to
    const flip = h(ToolButton, { key: "flip", src: icon("flip"), tooltip: t("FLIP_HINT"), onSelect: () => click("flip", 1) });
    const road = s.joins === "road", highways = tab === "HIGHWAYS", height = s.rows.find(r => r.name === "max_height");
    // One slider from the smallest highway to the largest (owner, 29 December 2026), with a picture of it. Where one direction has more lanes, a button gives them to the other one.
    const widths = s.widths || [], says_ = v => (widths[Math.round(v)] || {}).text || "";
    const highway = widths.length > 0 && h(SizeRow, { key: "highway", row: boxed({ ...own("highway", 0, widths.length - 1, 1, "", s.width), words: true, text: says_ }), texts, name: t("HIGHWAY"), about: t("HIGHWAY_HINT"), off: !s.hasWidth || widths.length < 2, onSet: (v, by = set) => by("highway", Math.round(v)),
        picture: v => { const w = widths[Math.round(v)]; return w && w.icon && h("img", { src: icon(w.icon), className: "instachange-road" + (s.turned !== s.left ? " instachange-turned" : "") }); },
        last: s.uneven && s.hasWidth && h(Tooltip, { tooltip: t("HIGHWAY_SWAP") }, h("div", { className: "instachange-lock" }, h(Button, { variant: "icon", tinted: true, src: icon("swap"), className: "instachange-lock-button instachange-on", onSelect: () => click("swap", 1) }))) });
    const place = [s.hasSpokes && line(own("spokes", s.leastSpokes, s.mostSpokes, 1, "", s.spokes), t("SPOKES"), t("SPOKES_HINT")),
        s.onAvenue ? line(own("lanes", s.leastLanes, s.mostLanes, 1, "", s.lanes), t("AVENUE_LANES"), t("LANES_HINT"), !s.hasLanes) : highway,
        road && line(own("roadLanes", 1, Math.max(2, s.roadMost), 1, "", s.roadMost > 1 ? Math.min(s.roadLanes, s.roadMost) : s.roadLanes), t("ROAD_LANES"), t("ROAD_LANES_HINT"), s.roadMost <= 1),
        !many && line(own("angle", s.leastAngle, s.mostAngle, 1, "°", s.angle), t("ANGLE"), t("ANGLE_HINT"), !s.hasAngle), ...bends, line(own("gap", s.leastGap, 80, 1, "m", s.gap), t("GAP"), t("GAP_HINT"), !s.hasGap)].filter(Boolean);
    const rows = s.rows.filter(r => r !== height), here = rows.filter(r => HIGHWAYS.has(r.name) === highways), most = [...here.filter(r => r.main), ...here.filter(r => !r.main && r.section === "shape")], ordered = [...most, ...here.filter(r => !most.includes(r))];
    // What stands below the tabs, and what is left of the place and of the solver's settings.
    // Below them the squares, on both tabs, in Simple and in Advanced and in one row, so they are always in sight and always in the same place (owner, 27 December 2026: "they can disappear"; 29 December: "presets to go in the simple UI also, same place as the advanced").
    // Without them Simple has room for three more rows.
    const squares = !!s.presets, room = kRows - 10 - (road && !s.type ? 1 : 0) + (squares || s.advanced ? 0 : 3), all = [...(highways ? place : []), ...ordered.map(sized)], shown = all.slice(0, room), left = highways ? place.slice(room) : [], rest = ordered.slice(Math.max(0, room - (all.length - ordered.length)));
    // Simple also keeps what the player has set and what the advice speaks of, so nothing works out of sight. At the end it moves nothing.
    // The sizes of a square are all set too, but the lit square says so already.
    const lit = squares && s.presets.some(x => x.on), extra = s.advanced ? [] : [...left.filter(x => x.key === "bend" && s.hasBend && (s.bend || s.bendSplit) || x.key === "secondBend" && s.hasSecondBend && (s.secondBend || s.secondBendSplit) || ways.includes(x.key) || wrong && wrong.name === x.key), ...rest.filter(r => r.fixed && !(lit && !GENERAL.has(r.section)) || r.advised).map(sized)];
    const part = section => rest.filter(r => r.section === section); // one title for a few settings of the highways, so that all of them have room
    // The ramps of a few types have so many settings that the titles between them would make them scroll.
    const titles = highways || !squares || rest.length < 16;
    const wanted = name => name !== tab && (name === "HIGHWAYS" && ways.some(w => PLACE.has(w)) || rows.some(r => HIGHWAYS.has(r.name) === (name === "HIGHWAYS") && (r.advised || r.name === s.over)));
    return h("div", { className: "instachange-panel" + (s.advanced ? " instachange-tall" : ""), ref: edge },
        h("div", { className: "instachange-top" },
            h("div", { className: "instachange-back" },
                h(ToolButton, { src: icon("undo"), disabled: !s.undo, tooltip: t(s.bulldozer ? "UNDO_BULLDOZER" : s.undo === "built" ? "UNDO_BUILT" : s.undo ? "UNDO" : "UNDO_NONE"), onSelect: () => click("undo", 1) }),
                h(Button, { variant: "flat", className: "instachange-button", disabled: !s.anyFixed, onSelect: () => click("reset", 1) }, t("RESET"))),
            h(Status, { s, texts }),
            h(Tooltip, { tooltip: t(other + "_HINT") }, h("div", null, h(Button, { variant: "flat", className: "instachange-button", onSelect: () => click("advanced", s.advanced ? 0 : 1) }, t(other))))),
        h("div", { className: "instachange-lines", onMouseDown: () => { mouse.current = true; } },
            h(Line, { title: t("SNAP") }, toggle(texts, s, "snapRoads", "Media/Tools/Snap Options/ExistingGeometry.svg", "SNAP_ROADS"), toggle(texts, s, "snapEnds", icon("ends"), "SNAP_ENDS")),
            // What a pull on a road end does, with the icons of the road tool (owner, 28 December 2026). Grey where no road can curve: with legs instead of two roads, and where both are there.
            h(Line, { title: t("LEGS") }, [["Straight", "LEGS_STRAIGHT"], ["SimpleCurve", "LEGS_CURVE"]].map(([file, tip], i) =>
                h(ToolButton, { key: tip, src: `Media/Tools/Net Tool/${file}.svg`, selected: s.legs === i, disabled: !s.hasBend && !s.hasSecondBend, tooltip: t(tip), onSelect: () => click("legs", i) }))),
            road && h(Line, { title: t("THROUGH") }, [[icon("through-highway"), t("THROUGH_HIGHWAY")], [icon("through-avenue"), t("THROUGH_AVENUE")]].map(([src, tooltip], i) =>
                h(ToolButton, { key: i, src, selected: s.avenue === !!i, disabled: s.place === "highway" || crossing, tooltip, onSelect: () => click("avenue", i) }))),
            h(Line, { title: t("PREFER") }, toggle(texts, s, "compact", icon("compact")), toggle(texts, s, "flow", icon("flow")), toggle(texts, s, "low", icon("low"))),
            // The mirror stands straight above the step of the row below, so the boxes with the arrows are in line too (owner, 29 December 2026). One degree a click: 15 were "way too large".
            h(Line, { title: t(fixed ? "FLIP" : sides ? "SIDE" : "ROTATION") },
                !fixed && (sides ? h(ToolButton, { src: TURN, tooltip: t("SIDE_HINT"), onSelect: turns(180) }) : h(Stepper, { value: `${s.rotation}°`, less: LEFT, more: RIGHT, tip: t("ROTATION_HINT"), onLess: turns(-1), onMore: turns(1), raw: String(s.rotation), onType: v => set("rotation", Math.round(v)), onRun: by => set("rotation", s.rotation + by) })), flip),
            h(Elevation, { s, texts, mouse }),
            // Another go at a picked type finds nearly the same again, so this works only for "Best fit". For other types it is grey and keeps the place that the roads' choice above has where one runs through, so the tabs stay where they are.
            (!s.type || !road) && h(Line, { title: t("VARIANT") }, h(Stepper, { value: s.variant, less: LEFT, more: RIGHT, tip: t("VARIANT_HINT"), lessTip: t("PREVIOUS"), moreTip: t("NEXT"), lessOff: !!s.type || s.variant <= 1, moreOff: !!s.type, dim: !!s.type, onLess: () => click("variant", -1), onMore: () => click("variant", 1) }))),
        h(Scrollable, { className: "instachange-group instachange-sizes", vertical: true, trackVisibility: "reserve" },
            line({ ...own("auto", 0, 1, 1, "", s.auto ? 1 : 0), toggle: true, silent: true }, t("AUTO"), t("AUTO_HINT")),
            h(SizeRow, { key: s.type + "size", row: boxed({ ...s.size, name: "size", step: 10, unit: "m", silent: true }), texts, auto: true, name: t("SIZE"), about: t("SIZE_HINT"), onSet: (v, by = set) => by("size", v), onFree: () => click("size", 0) }),
            height && sized(height),
            h("div", { key: "tabs", className: "instachange-tabs" }, ["HIGHWAYS", "RAMPS"].map(name => h(Tooltip, { key: name, tooltip: t(name + "_HINT") }, h("div", { className: "instachange-tab" },
                h(Button, { variant: "flat", className: "instachange-tab-button" + (name === tab ? " instachange-on" : ""), onSelect: () => show(name) }, t(name)), wanted(name) && h("div", { className: "instachange-dot" }))))),
            shown,
            extra),
        s.advanced && h(Scrollable, { key: tab, className: "instachange-more" + (squares ? " instachange-above" : ""), vertical: true, trackVisibility: "reserve" },
            left.length + [...part("shape"), ...part("legs")].length > 0 && h("div", { className: "instachange-part" }, left, [...part("shape"), ...part("legs")].map(sized)), // they go on from the rows above, so they need no title
            (highways ? [["slopes", "limits"]] : [["joints"], ["limits", "slopes"]]).map(k => { const these = k.flatMap(part); return these.length > 0 && h(Group, { key: k[0], title: titles && t(k[0]) }, these.map(sized)); }),
            highways && h("div", { className: "instachange-part instachange-ticks" }, ["tidy", "realistic"].map(n => h(Tick, { key: n, on: s[n], name: t(n.toUpperCase()), about: t(n.toUpperCase() + "_HINT"), onSet: v => click(n, v) })))),
        squares && h(Squares, { key: "squares", s, texts }),
        h("div", { className: "instachange-foot" },
            !others && h("div", { className: "instachange-facts" }, p && p.values.map(v => h(Fact, { key: v.text, v, texts })), p && p.price > 0 && h("div", { className: "instachange-price" }, h("img", { src: MONEY }), number(p.price))),
            h("div", { className: "instachange-buttons" }, h(AutoNavigationScope, null,
                others && h(Button, { variant: "flat", className: "instachange-button", onSelect: () => click("others", 1) }, t("OTHERS")),
                h(Tooltip, { tooltip: [t(s.placed ? "UNFREEZE_HINT" : "FREEZE_HINT") + ".", s.key && t("KEY", { A: s.key })].filter(Boolean).join(" ") }, h("div", null, h(Button, { variant: "flat", className: "instachange-button", disabled: !s.placed && !s.placeable, onSelect: () => click("placed", s.placed ? 0 : 1) }, t(s.placed ? "UNFREEZE" : "FREEZE")))),
                h(Button, { variant: "primary", className: "instachange-button", disabled: !s.placed || !s.ready, onSelect: () => click("build", 1) }, t("BUILD"))))));
}

// ---- into the game ----

/**
 * An error stops here and never reaches the game's own interface, where it would take all of it away. What is inside goes, and instead stands in its place. Many mods add rows to the game's tool options, so those have one
 * around them, and then only our options stand alone. Ours have one of their own, so a fault in them leaves the game's options and all menus as they are.
 */
class Guard extends Component {
    state = { broken: false };
    static getDerivedStateFromError() { return { broken: true }; }
    componentDidCatch(e) { console.error(`Instachange: ${this.props.what}: ` + (e && e.message || e)); }
    componentDidUpdate(before) { if (this.state.broken && before.tool !== this.props.tool) this.setState({ broken: false }); } // another tool, another try
    render() { return this.state.broken ? this.props.instead || null : this.props.children; }
}

/** All that is ours in the game's interface. */
function Ours() { const tool = useValue(activeTool$); return h(Guard, { tool: tool && tool.id, what: "the panel failed" }, h(Settings), h(Clean)); }
function Alone() { const mine = useTool(), clean = useClean(); return mine || clean ? h("div", { className: options.toolOptionsPanel }, h(Ours)) : null; }

/**
 * The bulldozer of the game's toolbar switches a mode of the builder while that is open. StaySystem does that once the game has taken it, so nothing here stands between a click and the game's own tiles: a hook on
 * selectAsset did (0.2.2 test build 224a6183), and then no road and no interchange could be picked any more (owner, 30 December 2026).
 */
const building = () => { try { return read(state$.value); } catch (e) { return {}; } };
/** "Back" (Esc) puts the bulldozer away first, and the next one closes the builder. */
const back = original => id => id === "Default Tool" && building().bulldozer ? set("bulldozer", 0) : original(id);

export const hasCSS = true;

export default registry => {
    // When a new version of the game has no such part any more, only that one is missing.
    const extend = (path, name, how) => { try { registry.extend(path, name, how); } catch (e) { console.error(`Instachange: the game has no ${name}: ` + (e && e.message || e)); } };
    extend(OPTIONS + "tool-options-panel.tsx", "ToolOptionsPanel", Original => forwardRef((props, ref) => { const tool = useValue(activeTool$); return h(Guard, { tool: tool && tool.id, what: "the tool options failed, perhaps through another mod", instead: h(Alone) }, h(Original, { ...props, ref })); }));
    extend(OPTIONS + "tool-options-panel.tsx", "useToolOptionsVisible", original => () => { const others = original(), mine = useTool(), clean = useClean(); return others || mine !== null || clean !== null; });
    extend(OPTIONS + "mouse-tool-options/mouse-tool-options.tsx", "MouseToolOptions", Original => props => h(Fragment, null, h(Original, props), h(Ours)));
    extend(DATA + "tool-bindings.ts", "selectTool", back);
};
