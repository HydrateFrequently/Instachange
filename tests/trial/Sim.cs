using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Threading; using Newtonsoft.Json.Linq; using Instachange; using RampSolver;
// The tool's own frame loop (InterchangeTool) without the game: same Planner, Choice, Trials. It notes each shape that would be drawn.
static class Sim { static int lanes; static bool quiet,last,ends; static HashSet<string> F;
  class Shown { public double t; public Drawn d; public string why; }
  class Tool {
    public Choice c=new Choice(); public Aim aim; Planner pl=new Planner(); Trials tr=new Trials(); public List<Shown> log=new List<Shown>(); Stopwatch w=Stopwatch.StartNew(); FakeCity city;
    bool changed=true, relax; Drawn old, live, dragPlan; public Drawn preview; Drawn.Handle? drag; string liveFor; double liveAt,moved; public double hand; bool gives, none; Drawn reached; Action backTo; double asked, good; int frames; string say="";
    public int asks, gaveSteps;
    public Tool(FakeCity city,string type){ this.city=city; Solving.game=city; c.Pick(Solver.Recipes.First(r=>r.name==type)); if(lanes>0) c.lanes=lanes; aim=Aim.At(city,new V(),c); }
    double Now=>w.Elapsed.TotalSeconds; public double T=>Now;
    Drawn Plan => drag!=null ? live : tr.Now ?? (relax?null:pl.Near);
    public bool Idle => reached==null && !changed && !pl.Busy && !relax && drag==null && tr.Done;
    public void Frame(){
      var news=pl.News(out bool done); 
      if(news!=null&&preview!=null){int i=news.FindIndex(p=>p.key==preview.key); if(i>=0) news[i]=preview;}
      if(drag!=null&&liveFor!=null){ var got=news?[0]??pl.Near; bool worse=got!=null&&got.Broken&&live!=null&&!live.Broken; if(worse) none=true; else if(got!=null){ if(!got.Broken){reached=got; backTo=c.Keep();} if(got!=live) say=(gaveNow>0?"gave"+gaveNow:"held")+(done?" end":" mid"); live=got; good=asked; none=false; } else if(done&&pl.Refused!=null&&!Gives()) none=true; }
      else if(news!=null||done&&!tr.Done){ say=(gaveNow>0?"gave"+gaveNow:"held")+(done?" end":" mid"); tr.Take(news,done); }
      if(drag!=null) Follow(false); Ask();
      if(relax&&!changed&&!pl.Busy&&drag==null){ relax=c.Again(pl.Refused==null?tr.Now??pl.Near:null,pl.Refused?.said); if(relax){gaveNow++;gaveSteps++;Change();} }
      if(reached!=null&&drag==null&&!relax&&!changed&&!pl.Busy&&tr.Done){ var to=reached; reached=null; if(tr.Now==null||tr.Now.Broken){ backTo(); c.Settle(); if(!c.auto) c.Hold(to,false,true); old=to; tr.Clear(); Change(); relax=c.Holds; gaveNow=9; } }
      var plan=!changed?Plan:null; if(plan!=null&&plan!=preview){ preview=plan; frames=0; log.Add(new Shown{t=Now,d=plan,why=say}); }
      else if(plan!=null&&++frames==5&&!plan.Broken&&drag==null) tr.Judge(plan,true);
    }
    public int gaveNow;
    void Change(){changed=true;moved=Now;}
    void Ask(){ if(!changed||drag!=null) return; c.between=c.Between(aim); changed=false; old=Plan??old; tr.Clear(); asks++; var sh=old??preview; pl.Start(c.AskOn(aim,sh,false,8),aim,c.rotation,sh!=null); }
    Drawn Shaped=>changed?null:Plan??(pl.Refused!=null?old:null);
    public void Slide(string n,double v){ relax=false; c.Settle(); if(Shaped!=null) c.Hold(Shaped); c.By(n); if(!c.Fix(n,v)) return; relax=c.Holds; gaveNow=0; Change(); }
    public void Take(Drawn.Handle h){ reached=null; dragPlan=live=preview; liveFor=null; liveAt=0; relax=none=false; good=h.value; hand=0; drag=h; c.By("drag"); c.Settle(); }
    void Follow(bool last){ if(!last&&(liveFor!=null&&pl.Busy||Now-liveAt<0.05)) return; var h=drag.Value; var row=Sheet.Find(c.Shape,h.knob); double v=Math.Max(row.least,Math.Min(row.most,h.value+hand)); if(Math.Abs(v-h.value)<0.05&&liveFor==null) return;
      string now=v.ToString("0.0"); if(now==liveFor&&!last) return; if(last&&none&&now==liveFor) v=good; liveFor=now; liveAt=Now; asked=v; c.Drag(dragPlan,h,false,v); if(last) return; gives=true; gaveNow=0; Live(); }
    void Live(){ asks++; var q=c.AskOn(aim,live,true,2); if(c.CanGive) q["nearest"]=false; pl.Start(q,aim,c.rotation,true); }
    bool Gives(){ if(!gives) return false; if(Now-liveAt>1.5){none=false;return true;} gives=c.Again(null,pl.Refused.said); if(gives){gaveNow++;gaveSteps++;Live();} return gives; }
    public void Drop(){ Follow(true); if(liveFor==null){drag=null;return;} if(Calm.s_Stays) c.Stays(); old=live; tr.Clear(); drag=null; Change(); relax=c.Holds; gaveNow=0; }
    public void Run(double s){ double e=Now+s; while(Now<e){Frame();Thread.Sleep(12);} }
    public bool Settle(double most){ double e=Now+most; while(Now<e){Frame(); if(Idle) return true; Thread.Sleep(12);} return false; }
  }
  // ---- how far shapes lie apart ----
  static Dictionary<string,V[]> Lines(Drawn d){ var r=new Dictionary<string,V[]>(); foreach(var g in d.roads.GroupBy(x=>x.track)){ var l=new List<V>(); foreach(var x in g){ var k=new Curved(x.curve[0],x.curve[1],x.curve[2],x.curve[3]); for(int i=0;i<=8;i++) l.Add(k.At(i/8.0).Flat);} var far=new double[l.Count]; for(int i=1;i<l.Count;i++) far[i]=far[i-1]+(l[i]-l[i-1]).Length; int j=0; var o=new V[9]; for(int i=0;i<9;i++){ double s=far[far.Length-1]*i/8; while(j<l.Count-2&&far[j+1]<s) j++; double f=far[j+1]-far[j]<1e-9?0:(s-far[j])/(far[j+1]-far[j]); o[i]=l[j]+(l[j+1]-l[j])*Math.Max(0,Math.Min(1,f)); } r[g.Key]=o; } return r; }
  static double Away(Dictionary<string,V[]> a,Dictionary<string,V[]> b,Func<string,bool> which,out string where){ double m=0; where=""; foreach(var x in a) if(which(x.Key)&&b.TryGetValue(x.Key,out var y)) for(int i=0;i<9;i++){ double l=(x.Value[i]-y[i]).Length; if(l>m){m=l;where=x.Key;} } return m; }
  static double Ends(Drawn a,Drawn b){ double m=0; foreach(var e in a.ends) foreach(var f in b.ends) if(e.own==f.own) m=Math.Max(m,(e.at.Flat-f.at.Flat).Length); return m; }
  static string Order(Drawn d)=>d.swapped==null?"":string.Join("|",d.swapped.Where(x=>!x.EndsWith(" up")).OrderBy(x=>x,StringComparer.Ordinal));
  // How much of all movement is undone again: 0 = straight to where it ends, 1 = all of it back and forth.
  static void Tell(string what,List<Shown> l,Drawn first,bool all){
    var seq=new List<Drawn>{first}; seq.AddRange(l.Select(x=>x.d)); var ln=seq.Select(Lines).ToList(); double path=0,big=0,ends=0; int over20=0,order=0,back=0; var by=new Dictionary<string,double[]>();
    for(int i=1;i<seq.Count;i++){ double m=Away(ln[i-1],ln[i],k=>true,out string where),e=Ends(seq[i-1],seq[i]); path+=m; big=Math.Max(big,m); ends=Math.Max(ends,e); if(m>20) over20++; bool o=Order(seq[i])!=Order(seq[i-1]); if(o) order++;
      bool b=false; if(i>1&&m>10){ double prev=Away(ln[i-2],ln[i-1],k=>true,out _),net=Away(ln[i-2],ln[i],k=>true,out _); if(prev>10&&net<0.6*Math.Max(m,prev)){back++;b=true;} }
      string w=l[i-1].why; if(!by.TryGetValue(w,out var z)) by[w]=z=new double[2]; z[0]++; z[1]+=m;
      if(all) Console.WriteLine(FormattableString.Invariant($"   {l[i-1].t:0.00} s {w,-10} moves {m,5:0} m ({where}), ends {e:0} m{(o?", BRIDGES":"")}{(b?", BACK":"")}{(seq[i].steeper?", steep":"")}{(seq[i].Broken?", broken":"")}")); }
    double net1=Away(ln[0],ln[ln.Count-1],k=>true,out _);
    Console.WriteLine(FormattableString.Invariant($"{what} | shapes {l.Count} | way {path:0} m for {net1:0} m | largest {big:0} m, ends {ends:0} m | over 20 m: {over20} | back: {back} | bridges: {order} | longest wait {Enumerable.Range(1,Math.Max(0,l.Count-1)).Select(i=>l[i].t-l[i-1].t).DefaultIfEmpty(0).Max():0.00} s | ")+string.Join(", ",by.OrderByDescending(x=>x.Value[1]).Select(x=>$"{x.Key} {x.Value[0]:0}x {x.Value[1]:0} m"))); Tot(what,path,net1,back,over20,l.Count,by); }
  static Dictionary<string,double[]> tot=new Dictionary<string,double[]>(); static Dictionary<string,double> why=new Dictionary<string,double>();
  static void Tot(string w,double p,double n,int b,int o,int c,Dictionary<string,double[]> by){ string k=w.Split('/')[0]; if(!tot.TryGetValue(k,out var t)) tot[k]=t=new double[6]; t[0]+=p;t[1]+=n;t[2]+=b;t[3]+=o;t[4]+=c;t[5]++; foreach(var x in by){ why.TryGetValue(k+" "+x.Key,out double q); why[k+" "+x.Key]=q+x.Value[1]; } }
  public static FakeCity Land(double rough,int seed){ var r=new Random(seed); var f=Enumerable.Range(0,7).Select(i=>{ double wave=new[]{1900,1300,900,640,450,330,240}[i],a=r.NextDouble()*Math.PI*2; return new[]{Math.Cos(a)*2*Math.PI/wave,Math.Sin(a)*2*Math.PI/wave,r.NextDouble()*6.28,rough*wave/1900*(0.7+0.6*r.NextDouble())}; }).ToArray(); return new FakeCity{ground=v=>500+f.Sum(k=>k[3]*Math.Sin(k[0]*v.x+k[1]*v.z+k[2]))}; }
  // How quickly the shape follows: the mouse goes 1 s at an even speed and then rests. Shown: the size that is on the map.
  static void Resp(string at,Func<Tool> begin,Tool one,List<Knob> knobs){ foreach(var h0 in one.preview.Handles().Where(h=>knobs.Any(k=>k.name==h.knob)).GroupBy(h=>h.knob).Select(g=>g.First())) foreach(int way in new[]{-1,1}) foreach(double reach in new[]{20.0,60}){ var k=knobs.First(x=>x.name==h0.knob); double end=(way<0?k.least:k.to)-h0.value; if(Math.Abs(end)<reach) continue; end=way*reach;
      var t=begin(); if(t==null) continue; var h=t.preview.Handles().First(x=>x.knob==h0.knob); t.log.Clear(); t.Take(h); double s=t.T; var lag=new List<double>(); double v0=t.preview.used[h.knob];
      while(t.T-s<2.5){ double f=Math.Min(1,t.T-s); t.hand=end*f; t.Frame(); if(f<1) lag.Add(Math.Abs(end*f-(t.preview.used[h.knob]-v0))); Thread.Sleep(16); }
      double got=t.preview.used[h.knob]-v0; var first=t.log.FirstOrDefault(x=>Math.Abs(x.d.used[h.knob]-v0)>0.3); int n1=t.log.Count(x=>x.t-s<=1); var tt=t.log.Where(x=>x.t-s<=1.2).Select(x=>x.t-s).ToList(); tt.Insert(0,0); double hole=Enumerable.Range(1,tt.Count-1).Select(i=>tt[i]-tt[i-1]).Concat(new[]{1-Math.Min(1,tt.Last())}).Max(); double at1=t.log.LastOrDefault(x=>x.t-s<=1)?.d.used[h.knob]-v0??0;
      Console.WriteLine(FormattableString.Invariant($"RESP {at.Replace(' ','_')} {h.knob} {end:0} first {(first==null?9:first.t-s):0.00} lag {lag.Average()/reach*100:0} pics {n1} hole {hole:0.00} at1 {at1/end*100:0} got {got/end*100:0}")); } }
  // The same pull, let go after 1 s while the mouse still moves: until everything has settled, how far it came, and what moved.
  static void Let(string at,Func<Tool> begin,Tool one,List<Knob> knobs){ foreach(var h0 in one.preview.Handles().Where(h=>knobs.Any(k=>k.name==h.knob)).GroupBy(h=>h.knob).Select(g=>g.First())) foreach(int way in new[]{-1,1}) foreach(double reach in new[]{20.0,60}){ var k=knobs.First(x=>x.name==h0.knob); double end=(way<0?k.least:k.to)-h0.value; if(Math.Abs(end)<reach) continue; end=way*reach;
      var t=begin(); if(t==null) continue; var h=t.preview.Handles().First(x=>x.knob==h0.knob); var first0=t.preview; t.log.Clear(); t.Take(h); double s=t.T, v0=t.preview.used[h.knob]; while(t.T-s<1){ t.hand=end*Math.Min(1,t.T-s); t.Frame(); Thread.Sleep(16); } t.hand=end; double e=t.T; int n=t.log.Count; t.Drop(); bool ok=t.Settle(20); double took=t.T-e;
      var seq=new[]{first0}.Concat(t.log.Select(x=>x.d)).Select(Lines).ToList(); int j=0; double a=0,b=0; for(int i=1;i<seq.Count;i++){ double m=Away(seq[i-1],seq[i],q=>true,out _); if(i<=n){ if(m>20) j++; a=Math.Max(a,m); } else b=Math.Max(b,m); }
      Console.WriteLine(FormattableString.Invariant($"LETGO {at.Replace(' ','_')} {h.knob} {end:0} took {took:0.00} got {(t.preview.used[h.knob]-v0)/end*100:0} jumps {j} jump {a:0} after {b:0} ok {(ok?1:0)}")); } }
  static void Main(string[] a){ lanes=a.Where(x=>x.StartsWith("l=")).Select(x=>int.Parse(x.Substring(2))).FirstOrDefault(); quiet=a.Contains("quiet"); last=a.Contains("last"); ends=a.Contains("ends");
    bool all=a.Contains("all"); var types=a.Where(x=>x.StartsWith("t=")).Select(x=>x.Substring(2)).ToList(); if(types.Count==0) types=new List<string>{"Diamond","Trumpet","Cloverleaf","Partial cloverleaf A","Turbine","Stack"}; var seeds=a.Where(x=>x.StartsWith("s=")).SelectMany(x=>x.Substring(2).Split(',')).Select(int.Parse).DefaultIfEmpty(1).ToList(); var roughs=a.Where(x=>x.StartsWith("r=")).SelectMany(x=>x.Substring(2).Split(',')).Select(double.Parse).DefaultIfEmpty(30).ToList();
    foreach(var type in types) foreach(double rough in roughs) foreach(int seed in seeds){ 
      string at=$"{type}, land {rough}, {seed}"; var city=Land(rough,seed); Func<Tool> begin=()=>{  var t=new Tool(city,type); return t.Settle(20)&&t.preview!=null?t:null; };
      var one=begin(); if(one==null||one.preview.Broken){ Console.WriteLine($"{at}: starts with {(one==null?"nothing":"a broken plan")}"); if(one==null) continue; } Console.WriteLine($"{at}: first plan{(one.preview.steeper?", steep":"")}, settings {string.Join(", ",one.preview.used.Select(u=>$"{u.Key} {u.Value:0.#}"))}");
      var knobs=Solver.Find(type).knobs.Where(k=>!k.whole&&!k.preset&&one.preview.used.ContainsKey(k.name)).Take(4).ToList();
      if(a.Contains("resp")){ if(!a.Contains("let")) Resp(at,begin,one,knobs); Let(at,begin,one,knobs); continue; }
      if(!a.Contains("onlydrag")) foreach(var k in knobs) foreach(bool up in new[]{false,true}){ var t=begin(); if(t==null) continue; double now=t.preview.used[k.name],to=up?k.to:k.least; if(Math.Abs(to-now)<(k.to-k.least)*0.1) continue; var first=t.preview; t.log.Clear();
        for(int i=1;i<=8;i++){ t.Slide(k.name,now+(to-now)*i/8); t.Run(0.25); } bool ok=t.Settle(30); Tell($"slider/ {at}: {k.name} {now:0} to {to:0}{(ok?"":" (NOT SETTLED)")}, asked {t.asks}",t.log,first,all); }
      if(!a.Contains("onlyslider")) foreach(var h0 in one.preview.Handles().Where(h=>knobs.Any(k=>k.name==h.knob)).GroupBy(h=>h.knob).Select(g=>g.First())) foreach(int way in new[]{-1,1}){ double sec=a.Where(x=>x.StartsWith("sec=")).Select(x=>double.Parse(x.Substring(4))).DefaultIfEmpty(2).First(); var want=a.FirstOrDefault(x=>x.StartsWith("k=")); if(want!=null&&want!="k="+h0.knob+(way<0?"-":"+")) continue; var t=begin(); if(t==null) continue; var h=t.preview.Handles().First(x=>x.knob==h0.knob); var k=knobs.First(x=>x.name==h.knob); double end=(way<0?k.least:k.to)-h.value; if(Math.Abs(end)<3) continue; if(a.Contains("up")&&(way<0||h.knob!="loop_radius")) continue; end=Math.Sign(end)*Math.Min(150,Math.Abs(end)); var first=t.preview; t.log.Clear(); t.Take(h); double s=t.T; V outw=h.pull??h.at.Flat*(1/h.at.Flat.Length); var mouse=new List<double[]>(); Action note=()=>{ V m=h.at.Flat+outw*(t.hand/h.perMetre); mouse.Add(new[]{t.T-s,m.x,m.z}); }; while(t.T-s<sec){ t.hand=end*(t.T-s)/sec; note(); t.Frame(); Thread.Sleep(12);} t.hand=end; note(); t.Run(0.5); double let=t.T-s; t.Drop(); bool ok=t.Settle(30); foreach(var df in a.Where(x=>x.StartsWith("dump="))) System.IO.File.WriteAllText(df.Substring(5),Newtonsoft.Json.JsonConvert.SerializeObject(new{let,mouse,shapes=new[]{new Shown{t=s,d=first}}.Concat(t.log).Select(x=>new{t=x.t-s,roads=x.d.roads.Select(r=>new{r.track,p=r.curve.SelectMany(q=>new[]{q.x,q.z})})})}));
        Tell($"drag/ {at}: {h.knob} by {end:0}{(ok?"":" (NOT SETTLED)")}, asked {t.asks}",t.log,first,all); }
    }
    foreach(var x in tot) Console.WriteLine(FormattableString.Invariant($"ALL {x.Key}: {x.Value[5]} moves, {x.Value[4]} shapes, way {x.Value[0]:0} m for {x.Value[1]:0} m, back {x.Value[2]:0}, over 20 m {x.Value[3]}")); foreach(var x in why.OrderByDescending(x=>x.Value)) Console.WriteLine($"  {x.Key}: {x.Value:0} m");
  }
}
