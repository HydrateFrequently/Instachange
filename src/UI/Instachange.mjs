/*
 * Cities: Skylines II UI Module
 *
 * Id: Instachange
 * Author: HydrateFrequently
 * Version: 0.1.1
 * Dependencies:
 */

// The quick settings beside the asset menu and the workshop panel. Everything shown comes as one text from PanelSystem (src/Mod/Panels.cs), everything
// set goes back through one trigger. It uses the game's own parts, so it looks and scales as the rest of the game. No build step: the game loads this file.

const { createElement: h, Component, Fragment, forwardRef, useState, useEffect, useMemo, useRef } = window.React;
const { bindValue, trigger, useValue } = window["cs2/api"];
const { useLocalization } = window["cs2/l10n"];
const { Panel, Tooltip, Button } = window["cs2/ui"];
const { getModule } = window["cs2/modding"];

const OPTIONS = "game-ui/game/components/tool-options/";
const { Section } = parts(OPTIONS + "mouse-tool-options/mouse-tool-options.tsx", "Section");
const { ToolButton } = parts(OPTIONS + "tool-button/tool-button.tsx", "ToolButton");
const { Slider } = parts("game-ui/common/input/slider/slider.tsx", "Slider");
const { Checkbox } = parts("game-ui/common/input/toggle/checkbox/checkbox.tsx", "Checkbox");
const { AutoNavigationScope } = parts("game-ui/common/focus/auto-navigation-scope.tsx", "AutoNavigationScope");
const { activeTool$ } = window["cs2/bindings"].tool, options = getModule(OPTIONS + "tool-options-panel.module.scss", "classes");
const field = getModule(OPTIONS + "mouse-tool-options/mouse-tool-options.module.scss", "classes");

const UP = "Media/Glyphs/ThickStrokeArrowUp.svg", DOWN = "Media/Glyphs/ThickStrokeArrowDown.svg", LEFT = "Media/Glyphs/ThickStrokeArrowLeft.svg", RIGHT = "Media/Glyphs/ThickStrokeArrowRight.svg";
const LOCK = "Media/Glyphs/Lock.svg", OPEN = "Media/Glyphs/OpenLock.svg", TURN = "Media/Glyphs/ArrowCircular.svg", MONEY = "Media/Game/Icons/Money.svg";
const icon = name => `coui://ui-mods/instachange/${name}.svg`;

const state$ = bindValue("instachange", "state", "{}");
const set = (name, value) => trigger("instachange", "set", name, Number(value));

function parts(path, ...names) { return Object.fromEntries(names.map(n => [n, getModule(path, n)])); }

/** What the tool says, or null while another tool is active. */
function useTool() {
    const text = useValue(state$);
    return useMemo(() => { const s = JSON.parse(text || "{}"); return s.rows ? s : null; }, [text]);
}

/** What the tool says that cleans up, or null while another one is active. */
function useClean() {
    const text = useValue(state$);
    return useMemo(() => JSON.parse(text || "{}").clean || null, [text]);
}

function useTexts() {
    const { translate } = useLocalization();
    return useMemo(() => {
        const of = kind => (id, args) => { let t = translate(`Instachange.${kind}[${id}]`, id) || id; for (const k in args || {}) t = t.replace(`{${k}}`, args[k]); return t; };
        return { t: of("TEXT"), setting: of("SETTING"), about: of("ABOUT") };
    }, [translate]);
}

const number = v => String(v).replace(/\B(?=(\d{3})+(?!\d))/g, "\u2009");
const shown = r => r.name === "corners" ? String(r.value + 1) : r.unit === "°" ? `${r.value}°` : r.unit ? `${r.value} ${r.unit}` : String(r.value);

// ---- quick settings ----

/** A line of the quick settings. The scope lets a gamepad go from button to button. */
const Line = ({ title, children }) => h(Section, { title: h("div", { className: "instachange-label" }, title) }, h(AutoNavigationScope, null, children));

/** Two arrows with the value between them, as the game's own number fields. */
function Stepper({ value, less, more, onLess, onMore, lessTip, moreTip, tip, lessOff, moreOff, dim }) {
    return h(Fragment, null,
        h(ToolButton, { className: field.startButton, src: less || DOWN, tooltip: lessTip, disabled: lessOff, onSelect: onLess }),
        h(Tooltip, { tooltip: tip }, h("div", { className: `${field.numberField} instachange-value${dim ? " instachange-dim" : ""}` }, value)),
        h(ToolButton, { className: field.endButton, src: more || UP, tooltip: moreTip, disabled: moreOff, onSelect: onMore }));
}

/** A setting of the solver with arrows. Dim while the solver chooses it. */
function RowStepper({ row, by, texts }) {
    const go = d => () => set("fix:" + row.name, Math.max(row.least, Math.min(row.most, row.value + d)));
    return h(Line, { title: texts.setting(row.name) },
        row.fixed && h(ToolButton, { src: icon("lock"), selected: true, tooltip: texts.t("FIXED"), onSelect: () => set("free:" + row.name, 0) }),
        h(Stepper, { value: shown(row), tip: texts.about(row.name), dim: !row.fixed, lessOff: row.value <= row.least, moreOff: row.value >= row.most, onLess: go(-by), onMore: go(by) }));
}

/** The value of a slider while it moves, and what to call when it does. The tool answers some frames later: until then the slider stays where it was put. */
function useSlide(value, step, onSet) {
    const [held, hold] = useState(null), timer = useRef(0);
    useEffect(() => { if (held === null) return; const id = setTimeout(() => hold(null), 700); return () => clearTimeout(id); }, [held]);
    useEffect(() => () => clearTimeout(timer.current), []);
    const slide = v => { v = Math.round(v / step) * step; hold(v); clearTimeout(timer.current); timer.current = setTimeout(() => onSet(v), 180); };
    return [held === null ? value : held, slide, held !== null];
}

/** A slider with its value. Dim while the solver chooses it. */
function QuickSlider({ title, about, size, step, unit, onSet, onFree, freeTip }) {
    const [value, slide, moving] = useSlide(size.value, step, onSet), fixed = size.fixed || moving;
    return h(Line, { title },
        size.fixed && h(ToolButton, { src: icon("lock"), selected: true, tooltip: freeTip, onSelect: onFree }),
        h(Tooltip, { tooltip: about }, h("div", { className: "instachange-quick" },
            h(Slider, { className: "instachange-bar", value: Math.max(size.least, Math.min(size.most, value)), start: size.least, end: size.most, onChange: slide }),
            h("div", { className: "instachange-number" + (fixed ? "" : " instachange-dim") }, `${number(value)} ${unit}`))));
}

const toggle = (texts, s, name, src, tip) => h(ToolButton, { key: name, src, selected: s[name], multiSelect: true, tooltip: texts.t(tip || name), onSelect: () => set(name, s[name] ? 0 : 1) });

function Quick() {
    const s = useTool(), texts = useTexts(); if (!s) return null;
    const { t } = texts, row = n => s.rows.find(r => r.name === n), sides = s.place === "highway" || s.place === "ends", turns = v => () => set("rotation", s.rotation + v);
    return h(Fragment, null,
        h(Line, { title: t("SNAP") }, toggle(texts, s, "snapRoads", "Media/Tools/Snap Options/ExistingGeometry.svg", "SNAP_ROADS"), toggle(texts, s, "snapEnds", icon("ends"), "SNAP_ENDS")),
        s.joins === "road" && s.place !== "highway" && s.place !== "crossing" && h(Line, { title: t("THROUGH") }, [[icon("through-highway"), t("THROUGH_HIGHWAY")], [icon("through-single"), t("THROUGH_SINGLE")], [icon("through-avenue"), t("THROUGH_AVENUE")]].map(([src, tooltip], i) =>
            h(ToolButton, { key: i, src, selected: s.through === i, tooltip, onSelect: () => set("through", i) }))),
        h(Line, { title: t("PREFER") }, toggle(texts, s, "compact", icon("compact")), toggle(texts, s, "flow", icon("flow")), toggle(texts, s, "low", icon("low"))),
        h(Line, { title: t("TRAFFIC") }, toggle(texts, s, "tidy", icon("tidy"), "TIDY_HINT"), toggle(texts, s, "realistic", icon("realistic"), "REALISTIC_HINT")),
        h(QuickSlider, { key: s.type || "", title: t("SIZE"), about: t("SIZE_HINT"), size: s.size, step: 10, unit: "m", onSet: v => set("size", v), onFree: () => set("size", 0), freeTip: t("SIZE_FIXED") }),
        h(RowStepper, { row: row("max_height"), by: 5, texts }),
        h(RowStepper, { row: row("joint_angle"), by: 1, texts }),
        s.hasSpokes && h(Line, { title: t("SPOKES") }, h(Stepper, { value: s.spokes, tip: t("SPOKES_HINT"), lessOff: s.spokes <= s.leastSpokes, moreOff: s.spokes >= s.mostSpokes, onLess: () => set("spokes", s.spokes - 1), onMore: () => set("spokes", s.spokes + 1) })),
        s.place !== "crossing" && (sides
            ? h(Line, { title: t("SIDE") }, h(ToolButton, { src: TURN, tooltip: t("SIDE_HINT"), onSelect: turns(180) }))
            : h(Line, { title: t("ROTATION") }, h(Stepper, { value: `${s.rotation}°`, less: LEFT, more: RIGHT, tip: t("ROTATION_HINT"), onLess: turns(-15), onMore: turns(15) }))),
        h(Line, { title: t("VARIANT") }, h(Stepper, { value: s.variant, less: LEFT, more: RIGHT, tip: t("VARIANT_HINT"), lessTip: t("PREVIOUS"), moreTip: t("NEXT"), lessOff: s.variant <= 1, onLess: () => set("variant", -1), onMore: () => set("variant", 1) })),
        h(Line, { title: t("ALL_SETTINGS") }, h(ToolButton, { src: icon("settings"), selected: s.workshop, tooltip: t("ALL_SETTINGS_HINT"), onSelect: () => set("workshop", s.workshop ? 0 : 1) })));
}

/** The settings of the tile that cleans up traffic rules. */
function Clean() {
    const s = useClean(), texts = useTexts(); if (!s) return null;
    const { t } = texts, busy = s.stage !== null, says = busy ? [t(s.stage) + (s.percent > 0 ? ` ${s.percent}%` : "")] : s.result === "CLEAN_DONE" ? [t("CLEAN_DONE", { N: s.cleaned }), s.kept > 0 && t("CLEAN_KEPT", { N: s.kept }), s.missed > 0 && t("CLEAN_MISSED", { N: s.missed })] : [s.result && t(s.result)];
    return h(Fragment, null,
        h(Line, { title: t("TRAFFIC") }, toggle(texts, s, "tidy", icon("tidy"), "TIDY_HINT"), toggle(texts, s, "realistic", icon("realistic"), "REALISTIC_HINT")),
        h(Line, { title: t("CLEAN_CITY") }, h(ToolButton, { src: icon("whole-city"), disabled: busy, tooltip: t("CLEAN_CITY_HINT"), onSelect: () => set("city", 1) })),
        says.filter(Boolean).length > 0 && h("div", { className: "instachange-result" }, says.filter(Boolean).map((x, i) => h("div", { key: i }, x))));
}

// ---- workshop ----

/** Two small tabs on the slider: how far this setting can go while the others stay. Faint while that is worked out again. */
function Marks({ row }) {
    if (row.from === undefined || row.most <= row.least) return null;
    const at = v => ({ left: `${100 * Math.max(0, Math.min(1, (v - row.least) / (row.most - row.least)))}%` });
    return h("div", { className: "instachange-marks" + (row.fresh ? "" : " instachange-old") }, h("div", { className: "instachange-mark", style: at(row.from) }), h("div", { className: "instachange-mark", style: at(row.to) }));
}

/** One size: its slider, its value, and a lock that says who chose it. */
function SizeRow({ row, texts, name, about, onSet, auto }) {
    const [value, send, moving] = useSlide(row.value, row.step, onSet || (x => set("fix:" + row.name, x)));
    const fixed = row.fixed || moving, title = name || texts.setting(row.name);
    // The tool shows on the map what this setting changes, while the pointer is on it or it is being moved. Not for a pointer that only passes.
    const [over, point] = useState(false), shows = over || moving;
    useEffect(() => { if (!shows) return; let sent = false; const id = setTimeout(() => { sent = true; set("point:" + row.name, 1); }, 80); return () => { clearTimeout(id); if (sent) set("point:" + row.name, 0); }; }, [shows, row.name]);
    return h("div", { className: "instachange-row" + (row.toggle ? " instachange-check" : ""), onMouseEnter: () => point(true), onMouseLeave: () => point(false) },
        h(Tooltip, { tooltip: [about || texts.about(row.name), row.fresh && texts.t("REACH", { A: shown({ ...row, value: row.from }), B: shown({ ...row, value: row.to }) })].filter(Boolean).join(" ") }, h("div", { className: "instachange-name" }, title)),
        row.toggle
            ? h("div", { className: "instachange-slider" }, h(Checkbox, { checked: value > 0.5, onChange: v => (onSet || (x => set("fix:" + row.name, x)))(v ? 1 : 0) }))
            : h("div", { className: "instachange-slider" }, h(Marks, { row }), h(Slider, { className: "instachange-bar", value, start: row.least, end: row.most, onChange: send })),
        h("div", { className: "instachange-number" + (fixed ? "" : " instachange-dim") }, row.toggle ? "" : row.text ? row.text(value) : shown({ ...row, value: Math.round(value * 10) / 10 })),
        onSet ? h("div", { className: "instachange-lock" })
            : h(Tooltip, { tooltip: texts.t(row.fixed ? "FIXED" : auto ? "FREE" : "HELD") }, h("div", { className: "instachange-lock" }, h(Button, { variant: "icon", tinted: true, src: row.fixed ? LOCK : OPEN, className: "instachange-lock-button" + (row.fixed ? " instachange-on" : ""), onSelect: () => set((row.fixed ? "free:" : "fix:") + row.name, row.value) }))));
}

function Group({ title, children }) { return h("div", { className: "instachange-group" }, h("div", { className: "instachange-title" }, title), children); }
function Stat({ name, children, warn }) { return h("div", { className: "instachange-stat" + (warn ? " instachange-warn" : "") }, h("div", { className: "instachange-stat-name" }, name), h("div", null, children)); }

function Status({ s, texts }) {
    const { t } = texts, p = s.plan, word = x => isNaN(x) ? texts.setting(x) : x; // a number, or a setting's name
    const [kind, text] = s.near && s.ready ? ["good", t("NEAR_READY")] : s.refused && s.holds ? ["bad", t("HOLDS")] : s.refused ? ["bad", t(s.refused) + (s.missing > 0 ? ` (${t("MISSING", { N: s.missing })})` : "")] : s.place === "built" ? ["good", t("BUILT")] : s.place === "none" ? ["", t("PIN")] : s.searching ? ["", t(p ? "BETTER" : "SEARCHING")] : s.ready ? ["good", t("READY")] : ["", ""];
    return h("div", { className: "instachange-status" },
        h("div", { className: "instachange-says " + kind }, text),
        s.advice && h("div", { className: "instachange-why" }, t(s.advice, { A: word(s.a), B: word(s.b) })),
        s.near && !s.ready && h("div", { className: "instachange-why" }, t("NEAR")),
        s.past && h("div", { className: "instachange-why" }, t("PAST")),
        p && p.weaves && h("div", { className: "instachange-warn" }, t("WEAVES")), p && p.steeper && h("div", { className: "instachange-warn" }, t("STEEPER")), p && p.zoned > 0 && h("div", { className: "instachange-warn" }, t("ZONED", { N: p.zoned })));
}

function Workshop() {
    const s = useTool(), texts = useTexts(); if (!s || !s.workshop) return null;
    const { t } = texts, p = s.plan, close = () => set("workshop", 0);
    const own = (name, least, most, step, unit, value) => ({ name, least, most, step, unit, value, fixed: true });
    // Bends come as 1 / km and are shown as a radius. The simple view has them only once they are set, like every other setting.
    const radius = v => Math.abs(v) < 0.1 ? t("STRAIGHT") : `${number(Math.round(100 / Math.abs(v)) * 10)} m`;
    const bend = (name, has, title) => has && (s.advanced || s[name] !== 0 || s[name + "Split"]) && h(SizeRow, { row: { ...own(name, -s.mostBend, s.mostBend, 0.05, "", s[name]), text: v => s[name + "Split"] && v === s[name] ? t("BEND_SPLIT") : radius(v) }, texts, name: title, about: t("BEND_HINT"), onSet: v => set(name, v) });
    const view = (id, all) => h(Tooltip, { tooltip: t(id + "_HINT") }, h("div", null, h(Button, { variant: "flat", className: "instachange-view" + (all === s.advanced ? " instachange-chosen" : ""), onSelect: () => set("advanced", all ? 1 : 0) }, t(id))));
    const footer = h("div", { className: "instachange-foot" }, h(Status, { s, texts }), h("div", { className: "instachange-buttons" }, h(AutoNavigationScope, null,
        s.refused && s.holds && h(Button, { variant: "flat", className: "instachange-button", onSelect: () => set("others", 1) }, t("OTHERS")),
        h(Button, { variant: "flat", className: "instachange-button", disabled: !s.anyFixed, onSelect: () => set("reset", 1) }, t("RESET")),
        h(Button, { variant: "primary", className: "instachange-button", disabled: !s.ready, onSelect: () => set("build", 1) }, t("BUILD")))));
    return h(Panel, { draggable: true, initialPosition: { x: 0.045, y: 0.35 }, className: "instachange-workshop" + (s.advanced ? "" : " instachange-simple"), contentClassName: "instachange-content", onClose: close, footer, header: h("div", { className: "instachange-header" }, s.found ? `${s.title}: ${s.found}` : s.title) },
        h("div", { className: "instachange-stats" },
            h(Stat, { name: t("SIZE") }, p ? `${p.width} × ${p.depth} m` : "–"), h(Stat, { name: t("HIGHEST") }, p ? `${p.top} m` : "–"), h(Stat, { name: t("TIGHTEST") }, p ? `${p.tight} m` : "–"),
            h(Stat, { name: t("PRICE") }, p && p.price > 0 ? h("div", { className: "instachange-price" }, h("img", { src: MONEY }), number(p.price)) : "–")),
        h("div", { className: "instachange-top" },
            h(AutoNavigationScope, null, h("div", { className: "instachange-views" }, view("SIMPLE", false), view("ADVANCED", true))),
            h(Tooltip, { tooltip: t("AUTO_HINT") }, h("div", { className: "instachange-auto" }, h(Checkbox, { checked: s.auto, onChange: v => set("auto", v ? 1 : 0) }), h("div", { className: "instachange-auto-name" }, t("AUTO"))))),
        (s.hasSpokes || s.hasAngle || s.hasLanes || s.roadMost > 1 || s.hasBend && (s.advanced || s.bend !== 0 || s.bendSplit) || s.hasGap && s.advanced) && h(Group, { title: t("PLACE") },
            s.hasSpokes && h(SizeRow, { row: own("spokes", s.leastSpokes, s.mostSpokes, 1, "", s.spokes), texts, name: t("SPOKES"), about: t("SPOKES_HINT"), onSet: v => set("spokes", v) }),
            s.hasLanes && h(SizeRow, { row: own("lanes", 2, s.mostLanes, 1, "", s.lanes), texts, name: s.joins === "road" ? t(s.onAvenue ? "AVENUE_LANES" : "HIGHWAY_LANES") : t("LANES"), about: t("LANES_HINT"), onSet: v => set("lanes", v) }),
            s.roadMost > 1 && h(SizeRow, { row: own("roadLanes", 1, s.roadMost, 1, "", Math.min(s.roadLanes, s.roadMost)), texts, name: t("ROAD_LANES"), about: t("ROAD_LANES_HINT"), onSet: v => set("roadLanes", v) }),
            s.hasAngle && h(SizeRow, { row: own("angle", s.leastAngle, s.mostAngle, 1, "°", s.angle), texts, name: t("ANGLE"), about: t("ANGLE_HINT"), onSet: v => set("angle", v) }),
            bend("bend", s.hasBend, s.joins === "road" ? t("BEND_HIGHWAY") : s.joins === "end" ? t("BEND_THROUGH") : t("BEND_FIRST")),
            bend("secondBend", s.hasSecondBend, s.joins === "road" ? t("BEND_ROAD") : s.joins === "end" ? t("BEND_ENDING") : t("BEND_SECOND")),
            s.hasGap && s.advanced && h(SizeRow, { row: own("gap", 20, 80, 1, "m", s.gap || 24), texts, name: t("GAP"), about: t("GAP_HINT"), onSet: v => set("gap", v) })),
        // The simple view leaves these to the small panel, which has them too.
        s.advanced && h(Group, { title: t("TRAFFIC") }, ["tidy", "realistic"].map(n => h(SizeRow, { key: n, row: { ...own(n, 0, 1, 1, "", s[n] ? 1 : 0), toggle: true }, texts, name: t(n.toUpperCase()), about: t(n.toUpperCase() + "_HINT"), onSet: v => set(n, v) }))),
        // The simple view also keeps what the player has set and what the advice speaks of, so nothing works out of sight.
        (s.advanced ? ["shape", "joints", "legs", "slopes", "limits"] : ["shape"]).map(k => { const rows = s.rows.filter(r => s.advanced ? r.section === k : r.main || r.fixed); return rows.length > 0 && h(Group, { key: k, title: t(k) }, rows.map(row => h(SizeRow, { key: s.type + row.name, row, texts, auto: s.auto }))); }));
}

// ---- into the game ----

/** Many mods add rows to the game's tool options. An error in one of them would take the whole interface away, so then only these options go, and ours stand alone. */
class Guard extends Component {
    state = { broken: false };
    static getDerivedStateFromError() { return { broken: true }; }
    componentDidCatch(e) { console.error("Instachange: the tool options failed, perhaps through another mod: " + (e && e.message || e)); }
    componentDidUpdate(before) { if (this.state.broken && before.tool !== this.props.tool) this.setState({ broken: false }); } // another tool, another try
    render() { return this.state.broken ? h(Alone) : this.props.children; }
}

function Alone() { const mine = useTool(); return mine ? h("div", { className: options.toolOptionsPanel }, h(Quick)) : null; }

export const hasCSS = true;

export default registry => {
    registry.extend(OPTIONS + "tool-options-panel.tsx", "ToolOptionsPanel", Original => forwardRef((props, ref) => { const tool = useValue(activeTool$); return h(Guard, { tool: tool && tool.id }, h(Original, { ...props, ref })); }));
    registry.extend(OPTIONS + "tool-options-panel.tsx", "useToolOptionsVisible", original => () => { const others = original(), mine = useTool(), clean = useClean(); return others || mine !== null || clean !== null; });
    registry.extend(OPTIONS + "mouse-tool-options/mouse-tool-options.tsx", "MouseToolOptions", Original => props => h(Fragment, null, h(Original, props), h(Quick), h(Clean)));
    registry.append("Game", Workshop);
};
