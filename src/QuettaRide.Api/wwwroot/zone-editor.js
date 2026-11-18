(() => {
    const data=JSON.parse(document.querySelector('#zone-data').textContent);
    const form=document.querySelector('.zone-form'), field=form.elements, frame=document.querySelector('#zone-map');
    const move=document.querySelector('#move-point'), undo=document.querySelector('#undo-point');
    const remove=document.querySelector('#remove-point'), count=document.querySelector('#point-count');
    let points=data.points, history=[];
    function render(fit=false) {
        const kind=field.kind.value, road=kind==='Road';
        field.radius.parentElement.hidden=!road; field.radius.disabled=!road;
        document.querySelector('#territory-options').hidden=kind!=='Territory';
        document.querySelector('#drawing-hint').textContent=kind==='Territory'
            ?'Tap the corners of the territory. Checked activities must take place inside the assigned territory.'
            :road?'Tap along the centre of the closed road. The red buffer blocks pickups and drop-offs and warns approaching riders.'
                 :'Tap around the edge of the closed area. The red area blocks pickups and drop-offs and warns approaching riders.';
        const minimum=road?2:3;
        count.textContent=points.length+' points · '+(points.length<minimum?'Add '+(minimum-points.length)+' more to publish':'Ready to publish');
        form.querySelector('[type=submit]').disabled=points.length<minimum;
        undo.disabled=!history.length;
        move.replaceChildren(new Option('Add next point',''),...points.map((p,i)=>new Option('Point '+(i+1),String(i))));
        remove.disabled=true;
        field.geometry.value=JSON.stringify(points);
        frame.contentWindow.quettaEditZones?.([...data.others,{kind,radius:Number(field.radius.value)||25,points,draft:true}],data.center,fit);
    }
    function remember(){history.push(points.slice());if(history.length>120)history.shift();}
    window.addEventListener('message',e=>{
        if(e.origin!==location.origin || e.source!==frame.contentWindow || e.data?.type!=='zone-point')return;
        const {lat,lng}=e.data;
        if(!Number.isFinite(lat)||!Number.isFinite(lng))return;
        if(move.value===''&&points.length>=120){count.textContent='Maximum 120 points. Move or remove an existing point.';return;}
        remember();
        const point={lat:+lat.toFixed(6),lng:+lng.toFixed(6)};
        if(move.value==='')points.push(point);else points[Number(move.value)]=point;
        render();
    });
    move.onchange=()=>{remove.disabled=move.value==='';count.textContent=move.value===''?'Tap to add a point.':'Tap the new position for point '+(Number(move.value)+1)+'.';};
    remove.onclick=()=>{if(move.value!==''){remember();points.splice(Number(move.value),1);render();}};
    undo.onclick=()=>{if(history.length){points=history.pop();render();}};
    field.kind.onchange=()=>render();field.radius.oninput=()=>render();
    document.querySelector('#fit-zone').onclick=()=>render(true);
    const search=document.querySelector('#zone-search'), find=document.querySelector('#find-place'), results=document.querySelector('#place-results');
    find.onclick=async()=>{
        if(!search.value.trim())return;
        find.disabled=true;results.textContent='Searching…';
        try {
            const response=await fetch('/admin/zones/places?q='+encodeURIComponent(search.value.trim()));
            if(!response.ok)throw new Error();
            const places=await response.json();results.textContent=places.length?'':'No matching places.';
            for(const p of places){
                const button=document.createElement('button');button.type='button';button.textContent=p.name;
                button.onclick=()=>frame.contentWindow.quettaCenterZoneMap?.(p.lat,p.lng);
                results.append(button);
            }
        }catch{results.textContent='Search unavailable. You can still pan and draw.';}
        finally{find.disabled=false;}
    };
    search.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();find.click();}};
    frame.addEventListener('load',()=>render(true));render(true);
    form.addEventListener('submit',async e=>{
        e.preventDefault();
        const submit=form.querySelector('[type=submit]');if(submit.disabled)return;
        submit.disabled=true;count.textContent='Publishing…';
        try{
            const response=await fetch(form.action,{method:'POST',body:new FormData(form),headers:{Accept:'application/json'}});
            const target=new URL(response.url);
            if(response.ok && response.redirected && target.origin===location.origin && target.pathname==='/admin/zones'){
                location.assign(target.href);return;
            }
            const error=await response.json().catch(()=>null);
            count.textContent=error?.error||'Could not publish. Check your session and try again.';
        }catch{count.textContent='Could not confirm publication. Check the published zones before retrying.';}
        submit.disabled=false;
    });
})();
