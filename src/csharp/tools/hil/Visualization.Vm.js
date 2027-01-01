// The bytecode cursor is (module, function, pc). Execution can visit that
// cursor many times, on different fibers. Never join on pc alone.
function createMachine(trace, elem, move) {
  const vm = trace.machine;
  const $ = id => document.getElementById(id);
  const tabs = ['bytecode','verifier'];
  if (vm.events) tabs.push('execution');
  document.body.classList.add('withMachine');
  const nav = document.querySelector('nav');
  for (const tab of tabs) nav.append(elem('button','',tab[0].toUpperCase()+tab.slice(1)));
  Array.from(nav.children).slice(-tabs.length).forEach((el,i) => el.id = tabs[i]);
  const steps = trace.steps, code = [], byPc = new Map(), sites = new Map();
  const events = vm.events || [];
  const graph = $('graph');
  const key = (m,f,p) => m + '/' + f + '/' + p;
  for (let i=0;i<steps.length;i++) {
    const s = steps[i];
    const span = key(s.file,s.at.start,s.at.end);
    if (!sites.has(span)) sites.set(span,[]);
    sites.get(span).push(i);
  }
  for (const fn of vm.functions) {
    fn.first = code.length;
    fn.incoming = new Map();
    for (const ins of fn.code) {
      ins.fn = fn;
      ins.i = code.length;
      ins.sites = sites.get(key(ins.file,ins.start,ins.end)) || [];
      ins.step = ins.sites.at(-1);
      ins.hits = [];
      byPc.set(key(fn.module,fn.id,ins.pc),ins);
      code.push(ins);
    }
    fn.code.forEach((ins,i) => {
      const add = at => {
        if (!fn.incoming.has(at)) fn.incoming.set(at,new Set());
        fn.incoming.get(at).add(ins.pc);
      };
      if (ins.target != null) add(ins.target);
      if (i+1 < fn.code.length && !['BR','RET','THROW','RETHROW_HANDLER','END_FINALLY'].includes(ins.op))
        add(fn.code[i+1].pc);
    });
  }
  const fibers = new Map(), totals = new Map();
  const switches = [];
  for (let i=0;i<events.length;i++) {
    const e = events[i];
    e.ins = byPc.get(key(e.module,e.fn,e.pc));
    e.ins?.hits.push(i);
    if (!fibers.has(e.fiber)) fibers.set(e.fiber,[]);
    const stack = fibers.get(e.fiber);
    stack.length = Math.max(0,e.depth-1);
    // Only a contiguous trace can attribute helper code to the caller.
    e.step = e.ins?.step ?? (!vm.filter ? stack.at(-1) : undefined);
    stack.push(e.step);
    if (e.step != null) totals.set(e.step,1+(totals.get(e.step)||0));
    if (i && events[i-1].fiber !== e.fiber) switches.push(i);
  }
  // Read the JSON payload only. Never insert or execute imported HTML.
  const picker = document.createElement('input');
  picker.type = 'file';
  picker.accept = '.html,.json';
  picker.hidden = true;
  document.body.append(picker);
  let comparison;
  function compare(other) {
    if (!Array.isArray(other?.events)) throw Error('Choose an execution recording.');
    if (other.filter !== vm.filter) throw Error('Use recordings with the same function filter.');
    const lookup = new Map();
    for (const fn of other.functions)
      for (const r of fn.code) lookup.set(key(fn.module,fn.id,r.pc),{...r,fn});
    // First appearances identify fibers even if the scheduler numbers them differently.
    const ordinal = (map,id) => {
      if (!map.has(id)) map.set(id,map.size);
      return map.get(id);
    };
    const left = new Map(), right = new Map();
    const boundary = (map,e,ins) => JSON.stringify([ordinal(map,e.fiber),e.depth,ins?.fn.name,ins?.file,ins?.start,ins?.op,e.result]);
    const count = Math.min(events.length,other.events.length);
    for (let i=0;i<count;i++) {
      const a = events[i], b = other.events[i];
      const peer = lookup.get(key(b.module,b.fn,b.pc));
      if (boundary(left,a,a.ins)!==boundary(right,b,peer))
        return {i,message:'Control flow differs',values:[label(a.ins)+' · '+a.result,label(peer)+' · '+b.result]};
      for (const side of ['before','after']) {
        const x = a[side], y = b[side];
        for (const slot of new Set([...Object.keys(x),...Object.keys(y)]))
          if (x[slot]!==y[slot])
            return {i,message:slot+' differs '+side+' dispatch',values:[x[slot]??'—',y[slot]??'—']};
      }
      if (a.gc!==b.gc || a.alloc!==b.alloc)
        return {i,message:'Heap activity differs',values:[a,b].map(e=>e.alloc+' allocations · '+e.gc+' collections')};
    }
    if (events.length !== other.events.length)
      return {i:Math.min(count,events.length-1),message:'The common prefix ends after '+count+' events.'};
    if (JSON.stringify(vm.console)!==JSON.stringify(other.console)) return {message:'Console writes differ.'};
    if (vm.outcome!==other.outcome) return {message:'Outcomes differ',values:[vm.outcome,other.outcome]};
    return {message:count+' recorded boundaries match.'};
  }
  picker.onchange = async () => {
    const file = picker.files[0];
    if (!file) return;
    try {
      if (file.size > 67108864) throw Error('Choose a file below 64 MiB.');
      const source = await file.text();
      const marker = 'id="recording">';
      const at = source.indexOf(marker);
      const payload = at < 0 ? source : source.slice(at+marker.length,source.indexOf('</scr'+'ipt>',at));
      const data = JSON.parse(payload);
      comparison = compare(data.machine ?? data);
    } catch (error) {
      comparison = {message:'Cannot compare · '+error.message};
    }
    picker.value = '';
    if (mode === 'execution') move(comparison.i ?? pos);
  };

  const button = (text,action,cls='link') => {
    const b = elem('button',cls,text);
    b.onclick = action;
    return b;
  };
  const note = text => elem('div','explain',text);
  const label = (ins) => ins ? ins.op + ' ' + (ins.args || '') : 'Outside bytecode capture';
  let mode, pos = 0, lastEvent = -1, selected, unmatched;
  const list = () => mode === 'execution' ? events : code;
  const length = () => Math.max(1,list().length);
  function select(tab,step,index) {
    const prior = selected;
    mode = tab;
    const exec = mode === 'execution';
    const rows = list();
    if (index == null && prior && (prior.step === step || prior.sites.includes(step) || events[lastEvent]?.step === step)) {
      if (!exec) index = prior.i;
      else if (events[lastEvent]?.ins === prior) index = lastEvent;
      else index = prior.hits[0];
    }
    if (index == null) index = rows.findIndex(r => r.step === step || (r.ins || r).sites?.includes(step));
    unmatched = index < 0;
    pos = Math.min(length()-1,Math.max(0,index));
    const row = rows[pos];
    selected = unmatched ? null : exec ? row?.ins : row;
    if (exec && !unmatched) lastEvent = pos;
    return unmatched ? step : row?.step ?? (events[lastEvent]?.ins === selected ? events[lastEvent]?.step : undefined);
  }
  function toolbar() {
    const bar = elem('div','machineTitle');
    const fn = selected?.fn;
    if (selected && mode !== 'execution' && selected.step == null && events[lastEvent]?.ins === selected && events[lastEvent]?.step != null)
      bar.append(elem('span','ok','Via caller'));
    const select = elem('select','machineSelect');
    select.setAttribute('aria-label','Bytecode function');
    for (const f of vm.functions) {
      if (!f.code.length) continue;
      const at = mode === 'execution' ? f.hit : f.first;
      if (at != null) select.add(new Option(f.name + '  ·  f' + f.id,at,false,f===fn));
    }
    if (!fn) select.selectedIndex = -1;
    select.onchange = () => move(Number(select.value));
    bar.append(select);
    if (selected) bar.append(elem('code','','pc '+selected.pc));
    bar.append(elem('span','spacer'));
    const verdict = elem('span',vm.loaded?'ok':'bad',vm.loaded?'Verified':'Rejected');
    bar.append(verdict);
    graph.append(bar);
    if (vm.error) graph.append(note(vm.error));
    if (vm.limited) graph.append(note('Bytecode preview limited. Some instructions may be unavailable.'));
  }
  events.forEach((e,i) => { if (e.ins) e.ins.fn.hit ??= i; });

  function windowOfCode(ins) {
    const rows = elem('div','disassembly');
    const start = Math.max(ins.fn.first, pos-6);
    for (let i=start; i<Math.min(ins.fn.first+ins.fn.code.length,pos+10); ++i) {
      const r = code[i];
      const b = button('',()=>move(i),'byteRow');
      if (r === ins) b.classList.add('here');
      b.append(elem('span','pc',r.pc),elem('strong','',r.op),elem('code','',r.args),
        elem('small','',r.hits.length ? r.hits.length+'×' : ''));
      b.title = r.bytes || '';
      rows.append(b);
    }
    graph.append(rows);
  }

  function verify(ins) {
    const f = ins.fn;
    const card = elem('div','machineCard');
    const status = ins.checked ? 'Instruction checks passed' : 'No passing check recorded';
    card.append(elem('strong',ins.checked?'ok':'bad',status),elem('pre','opline',label(ins)));
    if (f.error) card.append(note(f.error));
    if (f.limited) card.append(note('Verifier notes reached their capture limit.'));
    const rules = ['OPCODE-003(1)'];
    if (ins.checked) rules.push('VM-VER-015(1)');
    if (ins.target != null) rules.push('VM-VER-010(4)');
    if (ins.op === 'MOV' || ins.op === 'LD_LOCAL' || ins.op === 'ST_LOCAL') rules.push('VM-VER-013');
    const checks = ins.checks || [];
    if (checks.some(s => s.includes('miss:'))) rules.push('VM-VER-010(6)');
    card.append(elem('div','rules',rules.join('  ·  ')));
    const types = elem('div','slotTypes');
    const operands = new Set((ins.args || '').match(/\b[rl]\d+\b/g) || []);
    for (const [prefix,items] of [['r',f.regs],['l',f.locals]]) items.forEach((kind,i) => {
      const name = prefix+i;
      types.append(elem('code',operands.has(name)?'used':'',name+' '+kind));
    });
    card.append(elem('h3','','Declared frame kinds'),types);
    card.append(note('These kinds stay fixed across the instruction. Highlighted slots occur in its operands.'));
    for (const check of checks) card.append(elem('div','predicate',check));
    const incoming = [...(f.incoming.get(ins.pc) || [])];
    card.append(elem('h3','',incoming.length > 1 ? 'Control-flow join' : 'Control flow'));
    function edge(pc) {
      const peer = byPc.get(key(f.module,f.id,pc));
      return peer ? button('pc '+pc,()=>move(peer.i)) : elem('code','',pc);
    }
    const path = elem('div','path');
    for (const pc of incoming) path.append(edge(pc));
    if (incoming.length) path.append(' → ');
    path.append(elem('code','ok','pc '+ins.pc));
    if (ins.target != null) path.append(' → ',edge(ins.target));
    if (f.handlers.includes(ins.pc)) path.append(' · handler entry');
    card.append(path);
    if (f.handlers.length) {
      const handlers = elem('div','path','Handlers ');
      for (const pc of f.handlers) handlers.append(edge(pc));
      card.append(handlers);
    }
    graph.append(card);
  }

  // At most 63 delta pairs separate a cursor from its checkpoint.
  function states(i) {
    let start = i;
    while (start && !events[start].snapshot) --start;
    const before = Object.create(null);
    function apply(obj,changes) {
      for (const [k,v] of Object.entries(changes))
        if (v == null) delete obj[k]; else obj[k]=v;
    }
    for (let j=start;j<=i;j++) {
      apply(before,events[j].before);
      if (j<i) apply(before,events[j].after);
    }
    const after = {...before};
    apply(after,events[i].after);
    return {before,after};
  }
  function advance(ids) { move(ids.find(i=>i>pos) ?? ids[0]); }
  const collections = events.flatMap((e,i) => e.gc ? [i] : []);
  const allocations = events.flatMap((e,i) => e.alloc ? [i] : []);
  const expanded = new Set(['Changes']);
  let tracked;
  function follow(name) {
    const seen = [], changes = [];
    let prior;
    for (let i=0;i<events.length;i++) {
      const e = events[i];
      if (e.snapshot) prior = undefined;
      if (name in e.before) prior = e.before[name];
      if (prior!=null || e.after[name]!=null) seen.push(i);
      if (name in e.after) {
        if (prior!=null && e.after[name]!=null && e.after[name]!==prior) changes.push(i);
        prior = e.after[name];
      }
    }
    tracked = {name,seen,changes};
    move(pos);
  }
  function execution(e) {
    const box = elem('div','machineCard');
    const fiber = elem('div','path');
    fiber.append(elem('strong','ok','Fiber '+e.fiber),elem('span','','Depth '+e.depth+' → '+e.afterDepth),
      elem('span','',e.result),elem('span','spacer'),elem('code','','#'+e.n+' / '+vm.count));
    box.append(fiber,elem('pre','opline',label(e.ins)));
    const tags = elem('div','path');
    if (e.step != null) tags.append(elem('span','',totals.get(e.step)+' instructions '+(e.ins?.step == null ? 'via caller' : 'at this HIL step')));
    if (e.alloc) tags.append(elem('strong','ok','+'+e.alloc+(e.alloc===1?' allocation':' allocations')));
    if (e.gc) tags.append(elem('strong','ok',e.gc+(e.gc===1?' collection':' collections')));
    if (e.freed?.length) tags.append(elem('span','','Collected '+e.freed.map(id=>'@'+id).join(', ')));
    box.append(tags);
    const tools = elem('div','path');
    for (const [ids,title] of [[switches,'Fiber switch'],[allocations,'Allocation'],[collections,'Collection'],[e.ins?.hits,'Next hit']])
      if (ids?.length && (title !== 'Next hit' || ids.length>1)) tools.append(button(title+' ↗',()=>advance(ids)));
    tools.append(button('Compare run…',()=>picker.click()));
    box.append(tools);
    if (comparison) {
      const detail = elem('div','path',comparison.message);
      if (comparison.i != null) detail.append(button('Step '+(comparison.i+1),()=>move(comparison.i)));
      if (comparison.values) detail.append(note(comparison.values.join(' → ')));
      detail.append(button('Clear',()=>{ comparison=null; move(pos); }));
      box.append(detail);
    }
    if (tracked) {
      const {name,seen,changes} = tracked;
      const line = elem('div','path',name+' · '+seen.length+' observations');
      if (seen.length) line.append(button('First',()=>move(seen[0])),button('Last',()=>move(seen.at(-1))));
      if (changes.length) line.append(button('Next visible mutation',()=>advance(changes)));
      line.append(button('Unpin',()=>{tracked=null; move(pos);}));
      box.append(line);
    }
    graph.append(box);
    const {before,after} = states(pos);
    const keys = [...new Set([...Object.keys(before), ...Object.keys(after)])];
    if (vm.gcEvery) box.append(note('Collection requested every '+vm.gcEvery+' allocations.'));
    const transfer = e.depth !== e.afterDepth;
    function table(title,names,open) {
      const section = elem('details','changes');
      const heading = elem('summary','',title+' · '+names.length);
      section.append(heading);
      section.open = open || expanded.has(title);
      heading.onclick = () => { if (section.open) expanded.delete(title); else expanded.add(title); };
      const list = elem('div','stateTable');
      for (const name of names) {
        const a = before[name], b = after[name];
        const key = name.startsWith('@') ? button(name,()=>follow(name),'objectLink') : elem('b','',name);
        if (name.startsWith('@')) key.title = 'Follow this object through the recording';
        list.append(key,elem('code',a!==b?'old':'',a??'—'),elem('code',a!==b?'new':'',b??'—'));
      }
      if (names.length) section.append(list);
      else section.append(note('No visible changes at this boundary.'));
      graph.append(section);
    }
    const heading = elem('div','stateTable header');
    heading.append(elem('span','','Slot'),elem('span','','Before'),elem('span','','After'));
    graph.append(heading);
    if (transfer) graph.append(note('The active frame changed. Register names on opposite sides belong to different frames.'));
    table('Changes',keys.filter(k=>before[k]!==after[k]),true);
    table('Registers',keys.filter(k=>k.startsWith('r')));
    table('Locals',keys.filter(k=>k.startsWith('l')));
    table('Frames',keys.filter(k=>k.startsWith('frame') || k==='awaited by'));
    table('Heap references',keys.filter(k=>k.startsWith('@')));
    const log = elem('div','machineCard');
    log.append(elem('div','legend','Console · '+vm.console.length+' writes'));
    for (const line of vm.console.slice(-24)) {
      const idx = events.findIndex(x => x.n >= line.n);
      const row = elem('div','path');
      if (idx >= 0) row.append(button('#'+line.n,()=>move(idx)));
      row.append(elem('code',line.n<=e.n?'ok':'',line.text));
      log.append(row);
    }
    log.append(note('Run outcome · '+vm.outcome + (vm.filter?' · Filter '+vm.filter:'')));
    graph.append(log,note('Object IDs are local to this run. Previews follow up to 16 references, two levels deep and eight fields per object.'+
      (vm.clipped?' Frame or slot preview truncated.':'')));
  }
  function show() {
    toolbar();
    if (!list().length) {
      graph.append(note(vm.outcome || 'No instructions were available.'));
      return;
    }
    if (unmatched) {
      graph.append(note('No exact instruction match for this source step in this view.'),button('First instruction',()=>move(0)));
      return;
    }
    if (mode === 'execution') return execution(events[pos]);
    if (mode === 'verifier') verify(selected);
    else {
      const card = elem('div','machineCard');
      card.append(elem('pre','opline',label(selected)),elem('code','rules', selected.bytes),
        note(selected.fn.args+' arguments · '+selected.fn.regs.length+' registers · '+selected.fn.locals.length+' locals'));
      if (selected.target != null) {
        const next = byPc.get(key(selected.fn.module,selected.fn.id,selected.target));
        if (next) card.append(button('Branch to pc '+selected.target,()=>move(next.i)));
      }
      graph.append(card);
    }
    windowOfCode(selected);
  }
  return {tabs,select,show,length,position:()=>pos,
    first:tab => tab==='execution' ? events.findIndex(e=>e.step!=null) : code.findIndex(i=>i.step!=null),
    next:()=>{ const i=list().findIndex((r,j)=>j>pos && r.step!=null && r.step!==list()[pos]?.step); move(Math.max(i,0)); },
    label:i => label(mode==='execution'?events[i]?.ins:code[i]),
    tick:i => mode==='execution' ? (events[i]?.gc?'warning':events[i]?.alloc?'flow':events[i]?.step!=null?'value':'call') :
      code[i]?.target!=null ? 'flow' : code[i]?.step!=null?'value':'call'
  };
}
