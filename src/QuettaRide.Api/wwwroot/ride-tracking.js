const rideTracking = (() => {
    function roadPath(encoded) {
        if (!encoded || encoded.length > 16000) return [];
        let index=0, lat=0, lng=0;
        const points=[];
        function delta() {
            let value=0, shift=0;
            while(index<encoded.length && shift<=25) {
                const c=encoded.charCodeAt(index++)-63;
                if(c<0 || c>63) break;
                value|=(c&31)<<shift;
                if(c<32)return value&1 ? ~(value>>1) : value>>1;
                shift+=5;
            }
            return NaN;
        }
        while(index<encoded.length) {
            lat+=delta(); lng+=delta();
            if(!mapMotion.valid(lat/1e5,lng/1e5)) return [];
            points.push({lat:lat/1e5,lng:lng/1e5});
        }
        return points.length>1 ? points : [];
    }
    const shapes={
        Car:'M-4,-6 Q0,-9 4,-6 L5,5 Q5,8 2,8 L-2,8 Q-5,8 -5,5 Z M-3,-3 L3,-3 L2,0 L-2,0 Z',
        Rickshaw:'M0,-8 L3,-5 L3,-1 L5,0 L5,7 L-5,7 L-5,0 L-3,-1 L-3,-5 Z M-3,2 L3,2 L3,4 L-3,4 Z',
        Bike:'M-1,-9 L1,-9 L1,-6 L4,-6 L4,-4 L1,-4 L2,1 L2,4 L1,5 L1,9 L-1,9 L-1,5 L-2,4 L-2,1 L-1,-4 L-4,-4 L-4,-6 L-1,-6 Z'
    };
    function bind(draw,center,hide) {
        const button=document.getElementById('followRider');
        if(!button || !mapMotion.options.has('track'))return;
        const ur=mapMotion.options.get('lang')==='ur';
        let following=mapMotion.options.get('follow')==='1',last=null,frame=0,timer,sequence=-1,heading=null;
        function label(){
            button.textContent=following?(ur?'پیروی روکیں':'Stop following'):(ur?'رائیڈر کی پیروی':'Follow rider');
            button.setAttribute('aria-pressed',String(following));
        }
        button.onclick=()=>{following=!following;label();if(following&&last)center(last);};
        window.quettaFollow=on=>{following=!!on;label();if(following&&last)center(last);};
        window.quettaManualCamera=()=>{following=false;label();};
        window.quettaTrack=(version,fix)=>{
            if(version<sequence)return;
            sequence=version;
            if(!fix||!mapMotion.valid(fix.lat,fix.lng)){
                clearTimeout(timer);frame++;last=null;heading=null;following=false;button.hidden=true;hide();return;
            }
            const time=Date.parse(fix.observed), age=Date.now()-time;
            if(!Number.isFinite(time)||age < -10000||(last&&time<last.time))return;
            const old=last;
            const stale=!!fix.stale||age>90000;
            const target={lat:fix.lat,lng:fix.lng,time,accuracy:fix.accuracy};
            const east=old?(target.lng-old.lng)*111320*Math.cos(target.lat*Math.PI/180):0;
            const north=old?(target.lat-old.lat)*111320:0;
            const dist=Math.hypot(east,north), elapsed=old?(time-old.time)/1000:0;
            const noise=Math.max(5,old?.accuracy||0,fix.accuracy||0);
            if(old && !stale && elapsed>=0 && elapsed<=45 && dist>noise && (elapsed===0 || dist/elapsed>60))return;
            const stationary=old && !stale && dist<=noise;
            if(stationary){target.lat=old.lat;target.lng=old.lng;}
            const moving=old&&!stationary&&!stale&&elapsed>0&&elapsed<=45&&dist<=1000;
            clearTimeout(timer);
            const ticket=++frame;
            last=target;button.hidden=mapMotion.options.get('hud')==='0';label();
            if(moving)heading=(360+Math.atan2(east,north)*180/Math.PI)%360;
            else if(stale || !old || dist>1000)heading=null;
            if(moving)mapMotion.tween(650,p=>{
                if(frame===ticket)draw({lat:old.lat+(target.lat-old.lat)*p,lng:old.lng+(target.lng-old.lng)*p},false,heading);
            });
            else draw(target,stale,heading);
            if(following&&!stale&&!stationary)center(target);
            if(!stale)timer=setTimeout(()=>{if(last===target){frame++;heading=null;draw(target,true,null);}},Math.min(90000,Math.max(1,90001-age)));
        };
        label();
        if(window.quettaPending)window.quettaTrack(...window.quettaPending);
    }
    return {roadPath,shapes,bind};
})();
