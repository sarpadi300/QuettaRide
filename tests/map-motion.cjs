// Run with node --test tests/map-motion.cjs. Provider and DOM doubles avoid network and API keys.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const api = path.join(__dirname, '../src/QuettaRide.Api');
const load = name => readFileSync(path.join(api, name), 'utf8');
const motion = load('wwwroot/map-motion.js');
const street = load('wwwroot/street-map.html').match(/<script>\s*('use strict';[\s\S]+?)<\/script>/)[1];
const google = load('MapPage.cs').match(/(function initMap\(\)[\s\S]+?)<\/script>/)[1];
const fixes = 'priorLat=30.19&priorLng=67.01&riderLat=30.191&riderLng=67.012';
function fixture(fragment) {
    const frames = [], animations = [], ids = new Map();
    class Element {
        constructor() { Object.assign(this, { children: [], dataset: {}, style: {}, clientWidth: 360, clientHeight: 192 }); }
        append(...children) { this.children.push(...children); }
        replaceChildren(...children) { this.children=children; }
        remove() {}
        setAttribute(key, value) { this[key] = value; }
        animate() { animations.push(this); return { cancel() {} }; }
        setPointerCapture() {}
    }
    const get = id => {
        if (!ids.has(id)) ids.set(id, new Element());
        return ids.get(id);
    };
    const document = { hidden: false, body: new Element(), getElementById: get,
        querySelector: sel => get(sel.slice(1)), createElement: () => new Element(), createElementNS:()=>new Element() };
    const ctx = vm.createContext({ Event, URLSearchParams, location: { hash: '#' + fragment }, window: {dispatchEvent(){}},
        document, matchMedia: () => ({ matches: false }), performance: { now: () => 0 },
        requestAnimationFrame: cb => frames.push(cb), Image: Element, ResizeObserver: class { observe() {} } });
    vm.runInContext(motion, ctx);
    vm.runInContext(load('wwwroot/zone-shapes.js'),ctx);
    return { ctx, get, frames, animations, run: code => vm.runInContext(code, ctx) };
}
test('rider interpolates between two reported fixes and lands exactly at the latest fix', () => {
    const f = fixture(fixes);
    f.run("const positions=[];mapMotion.rider(mapMotion.point('rider'), p=>positions.push(p.lat))");
    assert.equal(f.run('positions[0]'), 30.19);
    f.frames.shift()(200);
    assert.ok(f.run('positions[1]>30.19 && positions[1]<30.191'));
    f.frames.shift()(650);
    assert.equal(f.run('positions.at(-1)'), 30.191);
    assert.equal(f.frames.length, 0);
});
for (const [mode, params] of [['reduced motion', fixes+'&motion=0'], ['stale', fixes+'&stale=1'],
    ['large jump', fixes.replace('priorLat=30.19', 'priorLat=29')], ['first fix', 'riderLat=30.191&riderLng=67.012']]) {
    test(mode+' shows latest location immediately', () => {
        const f = fixture(params);
        f.run("const positions=[];mapMotion.rider(mapMotion.point('rider'),p=>positions.push(p.lat))");
        assert.equal(f.frames.length, 0);
        assert.equal(f.run('positions.length===1 && positions[0]===30.191'), true);
    });
}
const trip = 'select=1&pickLat=30.19&pickLng=67.01&dropLat=30.21&dropLng=67.03&chosenLat=30.20&chosenLng=67.02';
test('editor renders road buffer and editable vertices and posts coordinates only on taps',()=>{
    const f=fixture('editor=1');const messages=[];
    f.ctx.parent={postMessage:m=>messages.push(m)};
    f.run(street);
    f.ctx.window.quettaEditZones([{kind:'Road',radius:25,draft:true,points:[{lat:30.19,lng:67},{lat:30.191,lng:67.002}]}],{lat:30.19,lng:67},true);
    assert.equal(f.get('boundaries').children.length,5);
    assert.equal(f.get('boundaries').children[4].textContent,'2');
    assert.equal(f.get('boundaries').children[0].stroke,'#b3152a');
    const m=f.get('map'),e={pointerId:1,clientX:155,clientY:70};
    m.onpointerdown(e);m.onpointerup(e);
    assert.equal(messages.length,1);assert.equal(messages[0].type,'zone-point');
    m.onpointerdown(e);m.onpointermove({...e,clientX:180});m.onpointerup({...e,clientX:180});assert.equal(messages.length,1);
});
test('staff editor adds, moves, removes and undoes points, preserves the draft on a rejected publish',async()=>{
    const f=fixture('');
    const field={kind:{value:'Road'},radius:{value:'25',parentElement:{}},geometry:{}};
    const submit={},events={};
    const form=f.get('zone-form');
    form.elements=field;form.querySelector=()=>submit;form.addEventListener=(k,v)=>{events[k]=v;};
    const frame=f.get('zone-map');
    frame.contentWindow={quettaEditZones(){}}; frame.addEventListener=()=>{};
    const move=f.get('move-point');move.replaceChildren=()=>{move.value='';};
    f.get('zone-data').textContent=JSON.stringify({center:{lat:30.19,lng:67},points:[],others:[]});
    const doc=f.ctx.document;doc.querySelector=s=>s==='.zone-form'?form:f.get(s.slice(1));
    f.ctx.Option=class {};f.ctx.URL=URL;f.ctx.FormData=class {};
    f.ctx.window.addEventListener=(k,v)=>{events[k]=v;};
    f.ctx.location.origin='http://local';
    f.run(load('wwwroot/zone-editor.js'));
    const tap=(lat,lng)=>events.message({origin:'http://local',source:frame.contentWindow,data:{type:'zone-point',lat,lng}});
    tap(30.19,67);tap(30.191,67);assert.equal(submit.disabled,false);
    move.value='0';tap(30.192,67);assert.equal(JSON.parse(field.geometry.value)[0].lat,30.192);
    move.value='1';f.get('remove-point').onclick();assert.equal(submit.disabled,true);
    f.get('undo-point').onclick();assert.equal(JSON.parse(field.geometry.value).length,2);
    const draft=field.geometry.value;
    f.ctx.fetch=async()=>({ok:false,url:'http://local/admin/zones/save',json:async()=>({error:'Reopen this zone.'})});
    await events.submit({preventDefault(){}});
    assert.equal(draft,field.geometry.value);assert.equal(f.get('point-count').textContent,'Reopen this zone.');
});
for(const reduced of [false,true]) test('street map gestures, Fit, offline retry and restored selection, reduced='+reduced, () => {
    const f=fixture(trip+'&motion='+(reduced?'0':'1'));
    f.run(street);
    assert.equal(f.get('lineKey').textContent, 'Direct line');
    assert.equal(f.get('lineKey').hidden,false);
    assert.equal(f.get('markers').children.length,3);
    f.ctx.window.quettaSetSelected(30.31,67.12,true);
    assert.equal(f.run('pins.length===3 && selected.xy[0]===project(30.31,67.12)[0]'),true);
    assert.ok(f.run('parseFloat(selected.el.style.left)>0 && parseFloat(selected.el.style.left)<map.clientWidth'));
    const level=f.run('z'); f.get('plus').onclick();assert.equal(f.run('z'),level+1);
    f.get('minus').onclick();assert.equal(f.run('z'),level);
    f.run('for(const tile of visibleTiles.values())tile.onerror()');assert.equal(f.get('notice').hidden,false);
    f.get('fit').onclick();assert.equal(f.get('notice').hidden,true);
    const map=f.get('map'), event={pointerId:1,clientX:140,clientY:75};
    map.onpointerdown(event);map.onpointermove({...event,clientX:190});map.onpointerup({...event,clientX:190});
    assert.equal(f.ctx.location.href,undefined);
    map.onpointerdown(event);map.onpointerup(event);
    assert.match(f.ctx.location.href,/^quettaride:\/\/pin\?lat=/);
    assert.equal(f.animations.length>0,!reduced);
});
test('Google provider creates trip guide, reuses chosen marker and sends native tap coordinates', () => {
    const f=fixture(trip+'&'+fixes);
    const markers=[], lines=[];
    let map;
    class MapDouble {
        constructor(){map=this;} fitBounds(){} getBounds(){return {contains:()=>false};}
        addListener(name,callback){this[name]=callback;} panTo(p){this.center=p;}
    }
    f.ctx.google={maps:{Map:MapDouble,LatLngBounds:class{extend(){}}, SymbolPath:{CIRCLE:1}, Animation:{DROP:1},
        Marker:class {constructor(o){Object.assign(this,o);markers.push(this);}
            setPosition(p){this.position=p;}setVisible(v){this.visible=v;}setAnimation(a){this.animation=a;}},
        Polyline:class {constructor(o){Object.assign(this,o);lines.push(this);}set(k,v){this[k]=v;}}}};
    f.run(google+';initMap()');
    assert.equal(lines.length,1);
    assert.equal(markers.length,4);
    assert.equal(markers[3].visible,true);
    f.ctx.window.quettaSetSelected(30.3,67.1,true);
    assert.equal(map.center.lat,30.3);
    map.click({latLng:{lat:()=>30.21,lng:()=>67.03}});
    assert.equal(f.ctx.location.href,'quettaride://pin?lat=30.21&lng=67.03');
    assert.equal(markers[3].position.lng,67.03);
});
