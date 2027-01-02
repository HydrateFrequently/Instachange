// The window that tunes how pulling feels. src/Mod/Tuning.cs puts it into the page of the game's panels when "Developer tools" is on, and it lies in the DLL, so it is not in Instachange.mjs.
// It goes on with instachangeTune(state) about four times a second. Everything in it has a fixed place, and it can be pulled elsewhere by its title.
(function () {
    var ID = "instachange-tuning", old = document.getElementById(ID); if (old) old.parentNode.removeChild(old);
    var BLUE = "#4bc3f1", DIM = "rgba(255,255,255,0.7)", FAINT = "rgba(255,255,255,0.16)", HINT = "For experimentation. \u201cUsual values\u201d restores the original settings. Point at a line for an explanation.";
    var send = function (name, value) { engine.trigger("instachange.tune", name, Number(value)); };
    var add = function (to, css, text) { var e = document.createElement("div"); e.style.cssText = css; if (text !== undefined) e.textContent = text; to.appendChild(e); return e; };
    var put = function (e, text) { if (e.textContent !== text) e.textContent = text; };
    // The game reports each move of the mouse, also outside the window, to the one who is held.
    var held = null;
    var move = function (e) { if (held) held.move(e); }, up = function () { if (held) { var h = held; held = null; if (h.end) h.end(); } };
    if (window.instachangeTuneOff) window.instachangeTuneOff();
    window.addEventListener("mousemove", move); window.addEventListener("mouseup", up);
    window.instachangeTuneOff = function () { window.removeEventListener("mousemove", move); window.removeEventListener("mouseup", up); };

    var box = add(document.body, "position:absolute;top:110rem;right:14rem;width:330rem;padding:0 12rem 12rem 12rem;box-sizing:border-box;border-radius:6rem;background-color:rgba(24,33,51,0.92);color:#ffffff;font-size:13rem;pointer-events:auto;user-select:none;z-index:9998;display:none;flex-direction:column;");
    box.id = ID;
    var button = function (to, text, css, go) {
        var b = add(to, "display:flex;align-items:center;justify-content:center;border-radius:3.4rem;background-color:" + FAINT + ";color:#ffffff;cursor:pointer;white-space:nowrap;" + css, text);
        b.onmouseenter = function () { b.style.backgroundColor = BLUE; }; b.onmouseleave = function () { b.style.backgroundColor = FAINT; }; b.onclick = go; return b;
    };

    // ---- the title, which moves the window ----
    var head = add(box, "display:flex;flex-direction:row;align-items:center;height:32rem;cursor:move;");
    add(head, "flex:1;font-size:14rem;pointer-events:none;", "Response to dragging");
    head.onmousedown = function (e) {
        if (e.target !== head) return; e.preventDefault(); var r = box.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top;
        held = { move: function (m) { box.style.right = "auto"; box.style.left = Math.max(0, Math.min(window.innerWidth - r.width, m.clientX - x)) + "px"; box.style.top = Math.max(0, Math.min(window.innerHeight - r.height, m.clientY - y)) + "px"; } };
    };
    button(head, "\u00d7", "width:20rem;height:20rem;font-size:16rem;", function () { send("close", 1); box.style.display = "none"; });

    // ---- how the pull goes ----
    var live = add(box, "display:flex;flex-direction:row;height:36rem;margin-bottom:6rem;border-bottom:1rem solid " + FAINT + ";"), facts = {};
    [["answer", "Last answer"], ["behind", "Behind mouse"], ["jump", "Largest jump"], ["after", "After release"]].forEach(function (f) { var c = add(live, "flex:1;display:flex;flex-direction:column;white-space:nowrap;"); add(c, "font-size:11rem;color:" + DIM + ";", f[1]); facts[f[0]] = add(c, "", ""); });

    // ---- whose solver: only in a build that has the older ones (tests/older.py) ----
    var likes = add(box, "display:none;flex-direction:column;margin-bottom:6rem;padding-bottom:6rem;border-bottom:1rem solid " + FAINT + ";"), choices = [], likeUntil = 0;
    add(likes, "height:18rem;white-space:nowrap;", "Solver"); var likeRow = add(likes, "display:flex;flex-direction:row;"), likeSaid = add(likes, "height:32rem;margin-top:4rem;font-size:12rem;color:" + DIM + ";overflow:hidden;", "");
    var paint = function (at) { choices.forEach(function (c, i) { c.on = i === at; c.b.style.backgroundColor = c.on ? BLUE : FAINT; }); };
    var like = function (s) {
        if (!s.likes) return; if (!choices.length) { likes.style.display = "flex"; s.likes.forEach(function (name, i) { var c = { b: button(likeRow, name, "flex:1;height:24rem;font-size:12rem;" + (i ? "margin-left:6rem;" : ""), function () { likeUntil = Date.now() + 700; paint(i); send("like", i); }) }; c.b.onmouseleave = function () { c.b.style.backgroundColor = c.on ? BLUE : FAINT; }; choices.push(c); }); paint(s.like); }
        put(likeSaid, s.likeSaid); if (Date.now() > likeUntil && !(choices[s.like] || {}).on) paint(s.like);
    };

    var rows = {}, body = add(box, "display:flex;flex-direction:column;"), ticks = add(box, "display:flex;flex-direction:column;margin-top:6rem;padding-top:6rem;border-top:1rem solid " + FAINT + ";");
    var about = add(box, "height:62rem;margin-top:6rem;font-size:12rem;color:" + DIM + ";overflow:hidden;", HINT);
    var tells = function (e, r) { e.onmouseenter = function () { put(about, r.about); }; e.onmouseleave = function () { if (!held) put(about, HINT); }; };
    var foot = add(box, "display:flex;flex-direction:row;margin-top:6rem;");
    button(foot, "Usual values", "flex:1;height:24rem;margin-right:8rem;", function () { send("reset", 1); });
    var copied = 0, copy = button(foot, "Copy values", "flex:1;height:24rem;", function () { send("copy", 1); put(copy, "Copied"); clearTimeout(copied); copied = setTimeout(function () { put(copy, "Copy values"); }, 1500); });

    var said = function (r, v) { return String(Math.round(v * 1000) / 1000) + " " + r.unit; };
    var draw = function (r) {
        var part = 100 * (r.value - r.least) / (r.most - r.least), usual = Math.abs(r.value - r.usual) < 1e-6;
        r.full.style.width = part + "%"; r.knob.style.left = part + "%"; put(r.number, said(r, r.value)); r.number.style.color = usual ? "#ffffff" : BLUE;
    };
    var slider = function (t) {
        var r = { name: t.name, about: t.about, unit: t.unit, least: t.least, most: t.most, step: t.step, usual: t.usual, value: t.value, until: 0 };
        var line = add(body, "display:flex;flex-direction:column;height:42rem;"); tells(line, r);
        var top = add(line, "display:flex;flex-direction:row;height:18rem;white-space:nowrap;"); add(top, "flex:1;", t.label); r.number = add(top, "", "");
        var low = add(line, "display:flex;flex-direction:row;align-items:center;height:20rem;");
        var to = function (v) { v = Math.max(r.least, Math.min(r.most, Math.round(v / r.step) * r.step)); r.until = Date.now() + 700; if (Math.abs(v - r.value) < 1e-9) return; r.value = v; draw(r); send(r.name, v); };
        var step = function (by) { return function () { to(r.value + by * r.step); send("done", 1); }; };
        button(low, "\u2212", "width:17rem;height:17rem;", step(-1));
        var track = add(low, "position:relative;flex:1;height:20rem;margin:0 10rem;cursor:pointer;"), rail = add(track, "position:absolute;left:0;right:0;top:8rem;height:4rem;border-radius:2rem;background-color:" + FAINT + ";pointer-events:none;");
        r.full = add(rail, "height:100%;border-radius:2rem;background-color:" + BLUE + ";");
        add(track, "position:absolute;top:3rem;width:2rem;height:14rem;margin-left:-1rem;background-color:" + DIM + ";pointer-events:none;", "").style.left = 100 * (r.usual - r.least) / (r.most - r.least) + "%";
        r.knob = add(track, "position:absolute;top:4rem;width:12rem;height:12rem;margin-left:-6rem;border-radius:6rem;background-color:#ffffff;pointer-events:none;");
        button(low, "+", "width:17rem;height:17rem;", step(1));
        track.onmousedown = function (e) { if (e.button) return; e.preventDefault(); var at = function (m) { var b = track.getBoundingClientRect(); to(r.least + (r.most - r.least) * Math.max(0, Math.min(1, (m.clientX - b.left) / b.width))); }; held = { row: r, move: at, end: function () { send("done", 1); } }; at(e); };
        rows[t.name] = r; draw(r);
    };
    var tick = function (t) {
        var r = { name: t.name, about: t.about, on: t.on, until: 0 }, line = add(ticks, "display:flex;flex-direction:row;align-items:center;height:22rem;cursor:pointer;white-space:nowrap;"); tells(line, r);
        var frame = add(line, "width:15rem;height:15rem;margin-right:8rem;box-sizing:border-box;padding:3rem;border:1rem solid " + DIM + ";border-radius:3rem;pointer-events:none;"); r.dot = add(frame, "width:100%;height:100%;border-radius:1rem;background-color:" + BLUE + ";"); add(line, "pointer-events:none;", t.label);
        r.draw = function () { r.dot.style.visibility = r.on ? "inherit" : "hidden"; };
        line.onclick = function () { r.on = !r.on; r.until = Date.now() + 700; r.draw(); send(r.name, r.on ? 1 : 0); send("done", 1); }; rows[t.name] = r; r.draw();
    };

    // The tool answers some frames later: until then a line stays as it was set here. A reset comes from here too, and counts at once.
    window.instachangeTune = function (s) {
        if (!document.getElementById(ID)) return false; box.style.display = s.shown ? "flex" : "none"; if (!s.shown) return true;
        for (var f in facts) put(facts[f], s.live[f]); like(s);
        s.tunes.forEach(function (t) { var r = rows[t.name]; if (!r) return slider(t); if (held && held.row === r || Date.now() < r.until) return; if (r.value !== t.value) { r.value = t.value; draw(r); } });
        s.ticks.forEach(function (t) { var r = rows[t.name]; if (!r) return tick(t); if (Date.now() < r.until || r.on === t.on) return; r.on = t.on; r.draw(); });
        return true;
    };
    engine.trigger("instachange.tune", "there", 1);
})();
