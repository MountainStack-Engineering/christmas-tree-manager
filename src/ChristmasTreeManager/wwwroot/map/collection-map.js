// Leaflet and the adapted OSM extract are served by CTM. No tile or geocoding API.
import "./leaflet.js";
const L = window.L;
const bounds = [[47.79, 12.54], [47.96, 12.80]];
const night = ["#2b3340","#1c3939","#347697","#363f4b","#4388a6","#48525b","#59616b","#566475","#89644b"];
const day = ["#ebe9e6", "#cde5c8", "#91cde9", "#d9d4ce", "#85c8e8", "#bcb9b6", "#fff", "#fff", "#ffda89"];
let data;

async function localData() {
    const response = await fetch("map/traunstein.json.gz");
    if (!response.ok) throw new Error("Kartendaten fehlen");
    const bytes = await response.arrayBuffer();
    const source = new Blob([bytes]).stream();
    const stream = new Uint8Array(bytes)[0] === 31 ? source.pipeThrough(new DecompressionStream("gzip")) : source;
    const rows = await new Response(stream).json();
    // Project once. Index by tile at zoom 14 to keep detailed views inexpensive.
    const buckets = new Map();
    for (const [layer, name, ...coords] of rows) {
        const path = new Path2D();
        const box = new L.Bounds();
        let first, last;
        for (let i = 0; i < coords.length; i += 2) {
            const point = L.CRS.EPSG3857.latLngToPoint(L.latLng(47.79 + coords[i+1]/1e5, 12.54 + coords[i]/1e5), 14);
            if (!i) { first = point; path.moveTo(point.x, point.y); }
            else path.lineTo(point.x, point.y);
            last = point;
            box.extend(point);
        }
        const item = { layer, name, path, box, first, last };
        for (let x = Math.floor(box.min.x/256); x <= Math.floor(box.max.x/256); x++) {
            for (let y = Math.floor(box.min.y/256); y <= Math.floor(box.max.y/256); y++) {
                const key = x * 16384 + y;
                if (!buckets.has(key)) buckets.set(key, []);
                buckets.get(key).push(item);
            }
        }
    }
    return buckets;
}

function basemap(buckets, fleet) {
    const colors = fleet ? night : day;
    const grid = L.gridLayer({noWrap:true, bounds, keepBuffer:1});
    grid.createTile = ({x,y,z}) => {
        const tile = document.createElement("canvas");
        const pixel = Math.min(2, window.devicePixelRatio || 1);
        tile.width = tile.height = 256 * pixel;
        const ctx = tile.getContext("2d");
        ctx.scale(pixel,pixel);
        ctx.fillStyle = fleet ? "#202934" : "#eff0e7";
        ctx.fillRect(0,0,256,256);
        const scale = 2 ** (z-14);
        const items = new Set();
        for (let a = Math.floor((x-0.1)/scale); a <= (x+1.1)/scale; a++) {
            for (let b = Math.floor((y-0.1)/scale); b <= (y+1.1)/scale; b++) {
                for (const row of buckets.get(a * 16384 + b) || []) items.add(row);
            }
        }
        ctx.save();
        ctx.translate(-x*256,-y*256);
        ctx.scale(scale,scale);
        ctx.lineJoin = ctx.lineCap = "round";
        const labels = [];
        for (const row of [...items].sort((a,b) => a.layer-b.layer)) {
            const {layer, path, box, name, first, last} = row;
            if (box.max.x*scale < x*256-22 || box.min.x*scale > x*256+278 ||
                box.max.y*scale < y*256-22 || box.min.y*scale > y*256+278) continue;
            if (layer === 3 && z < 16 || layer === 6 && z < 15) continue;
            if (layer < 4) {
                ctx.fillStyle = colors[layer];
                ctx.fill(path);
            } else if (layer < 9) {
                ctx.strokeStyle = colors[layer];
                const width = [0,0,0,0,3,1.8,2,4.5,6.5][layer];
                ctx.lineWidth = width*Math.max(.28,scale**.53)/scale;
                ctx.stroke(path);
            }
            if (!name || (layer < 9 && (z < 15 || first.distanceTo(last)*scale < name.length*7))
                || (layer === 9 && z < 13)) continue;
            const center = first.add(last).multiplyBy(scale/2);
            const left = center.x - x*256, top = center.y - y*256;
            if (left < 0 || left >= 256 || top < 0 || top >= 256) continue;
            const angle = layer >= 9 ? 0 : Math.atan2(last.y-first.y, last.x-first.x);
            labels.push({left, top, angle, name, layer});
        }
        ctx.restore();
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        const used = [];
        for (const label of labels.reverse()) {
            const {left,top,angle,name,layer} = label;
            ctx.font = layer === 10 ? "bold 16px system-ui" : layer === 9 ? "bold 12px system-ui" : "11px system-ui";
            const size = ctx.measureText(name).width/2;
            const w = Math.abs(Math.cos(angle))*size+8, h = Math.abs(Math.sin(angle))*size+8;
            if (left<w || top<h || left>256-w || top>256-h ||
                used.some(r => Math.abs(r.x-left)<w+r.w && Math.abs(r.y-top)<h+r.h)) continue;
            used.push({x:left,y:top,w,h});
            ctx.save();
            ctx.translate(left,top);
            ctx.rotate(Math.abs(angle)>Math.PI/2 ? angle+Math.PI : angle);
            ctx.lineWidth = 3;
            ctx.strokeStyle = fleet ? "#16212ef2" : "#fffffff2";
            ctx.strokeText(name,0,0);
            ctx.fillStyle = fleet ? (layer >= 9 ? "#d0dbe7" : "#abb9c8") : (layer >= 9 ? "#383d43" : "#596069");
            ctx.fillText(name,0,0);
            ctx.restore();
        }
        return tile;
    };
    return grid;
}

export async function create(element, receiver) {
    const view = await prepare(element, receiver);
    if (!view) return;
    return {
        update(stops, current, filter, picking, editing, pin) {
            // Keep the next stop visible without scrolling the phone away from the action buttons.
            const row = element.closest(".run-split")?.querySelector('.run-row[aria-pressed="true"]');
            if (row) {
                const list = row.parentElement;
                const top = row.getBoundingClientRect().top - list.getBoundingClientRect().top;
                if (top < 0 || top + row.offsetHeight * 2 > list.clientHeight) list.scrollTop += top;
            }
            view.update(stops, current, filter, picking, editing, pin);
            if (picking) element.closest(".run-geography")?.scrollIntoView({block:"center"});
        }
    };
}

async function prepare(element, receiver) {
    if (element.clientWidth) return mount(element, receiver);

    // Keep only the most recent selection until the mobile map is opened.
    let live, pending;
    const visible = new ResizeObserver(async () => {
        if (!element.clientWidth) return;
        cleanup();
        try {
            live = await mount(element, receiver);
            if (live && pending) live.update(...pending);
        } catch {
            if (element.isConnected) element.textContent = "Karte nicht verfügbar. Bitte die Liste verwenden.";
        }
    });
    const removed = new MutationObserver(() => { if (!element.isConnected) cleanup(); });
    function cleanup() { visible.disconnect(); removed.disconnect(); }
    visible.observe(element);
    removed.observe(document.body,{childList:true,subtree:true});
    return { update(...args) { if (live) live.update(...args); else pending = args; } };
}

async function baseMap(element, fleet = false) {
    const layers = await (data ??= localData().catch(error => { data = null; throw error; }));
    if (!element.isConnected) return;
    const map = L.map(element, {minZoom:fleet ? 10 : 12, maxZoom:19, maxBounds:bounds, preferCanvas:true,
        zoomControl:false, attributionControl:false}).setView([47.87,12.67],13);
    L.control.zoom({position:fleet ? "bottomleft" : "topleft", zoomInTitle:"Vergrößern",zoomOutTitle:"Verkleinern"}).addTo(map);
    L.control.attribution({prefix:false}).addAttribution(
        '<a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">© OpenStreetMap-Mitwirkende</a> · <a href="map/credits.txt" target="_blank">Daten</a>').addTo(map);
    basemap(layers, fleet).addTo(map);
    return map;
}

export async function createFleet(element) {
    const map = await baseMap(element, true);
    if (!map) return;
    const pins = new Map();
    const fit = () => {
        const margin = Math.min(165, Math.max(56, element.clientWidth * .085));
        if (pins.size) map.fitBounds([...pins.values()].map(item => item.pin.getLatLng()),
            {paddingTopLeft:[margin,Math.min(190, margin + 48)], paddingBottomRight:[margin,54], maxZoom:16, animate:false});
        else map.setView([47.87,12.67],13);
    };
    const reset = L.control({position:"topright"});
    reset.onAdd = () => {
        const button = L.DomUtil.create("button","run-fit");
        button.type = "button";
        button.textContent = "Alle Fahrzeuge";
        L.DomEvent.disableClickPropagation(button);
        button.onclick = fit;
        return button;
    };
    reset.addTo(map);
    const resize = new ResizeObserver(() => {
        map.invalidateSize({animate:false});
        fit();
    });
    resize.observe(element);
    function remove(id) {
        const item = pins.get(id);
        if (!item) return;
        clearTimeout(item.expiry);
        clearTimeout(item.stale);
        item.pin.remove();
        item.area.remove();
        pins.delete(id);
    }
    let disposed = false;
    const observer = new MutationObserver(() => { if (!element.isConnected) dispose(); });
    observer.observe(document.body,{childList:true,subtree:true});
    function dispose() {
        if (disposed) return;
        disposed = true;
        observer.disconnect();
        resize.disconnect();
        for (const id of pins.keys()) remove(id);
        map.remove();
    }
    return {
        update(rows) {
            if (disposed) return;
            let fitNew = false;
            const ids = new Set(rows.map(r => r.id));
            for (const id of pins.keys()) if (!ids.has(id)) remove(id);
            for (const row of rows) {
                const xy = [row.point.lat, row.point.lng];
                let item = pins.get(row.id);
                if (!item) {
                    const icon = L.divIcon({className:"fleet-pin",iconSize:[36,36],iconAnchor:[18,18],
                        html:'<svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2" aria-hidden="true"><path d="M3 17V6h12v11H9M15 10h4l3 4v3h-2M3 17h1M14 17h2"/><circle cx="6.5" cy="17" r="2.5"/><circle cx="18" cy="17" r="2.5"/></svg>'});
                    const area = L.circle(xy,{radius:row.accuracy,interactive:false,weight:1,color:"#b91e12",fillOpacity:.08}).addTo(map);
                    const pin = L.marker(xy, {icon, riseOnHover:true}).addTo(map);
                    const label = document.createElement("span");
                    pin.bindTooltip(label,{permanent:true, direction:"top", offset:[0,-23]});
                    const info = document.createElement("div");
                    pin.bindPopup(info,{offset:[0,-13], maxWidth:195, autoPanPaddingTopLeft:[6,64]});
                    item = {pin,area,label,info};
                    pins.set(row.id, item);
                    fitNew = true;
                }
                item.pin.setLatLng(xy);
                item.area.setLatLng(xy).setRadius(row.accuracy);
                item.info.textContent = row.vehicle + " · " + row.tour + " · " + row.progress + " · " + row.time + " Uhr · ±" + row.accuracy + " m";
                const freshness = stale => {
                    item.label.textContent = row.vehicle + (stale ? " · veraltet" : "");
                    item.pin.getElement().classList.toggle("fleet-pin-old", stale);
                    item.pin.getElement().setAttribute("aria-label", item.label.textContent);
                };
                clearTimeout(item.expiry);
                clearTimeout(item.stale);
                freshness(row.expiresIn <= 45000);
                if (row.expiresIn > 45000) item.stale = setTimeout(() => freshness(true), row.expiresIn - 45000);
                item.expiry = setTimeout(() => remove(row.id), row.expiresIn);
            }
            const overview = element.closest("[data-wall]") && ![...pins.values()].some(item => item.pin.isPopupOpen());
            if (fitNew || (overview && [...pins.values()].some(item => !map.getBounds().pad(-0.05).contains(item.pin.getLatLng())))) fit();
        },
        focus(id) {
            const item = pins.get(id);
            if (!disposed && item) {
                element.scrollIntoView({block:"center"});
                map.setView(item.pin.getLatLng(),17,{animate:false});
                item.pin.openPopup();
            }
        },
        dispose
    };
}

async function mount(element, receiver) {
    const map = await baseMap(element);
    if (!map) return;
    const markers = L.layerGroup().addTo(map);
    const gps = vehicleLocation(map);
    let placing = false;
    function place(event) {
        const {lat,lng} = event.latlng;
        if (!placing || !L.latLngBounds(bounds).contains(event.latlng)) return;
        receiver.invokeMethodAsync("Place",lat,lng).then(() => {
            element.closest(".run-split")?.querySelector(".crew-edit")?.scrollIntoView({block:"center"});
        });
    }
    map.on("click",place);
    let extent, previous, selected;
    const fit = () => extent?.isValid() ? map.fitBounds(extent,{padding:[42,54], maxZoom:17, animate:false})
        : map.setView([47.87,12.67],13);
    const reset = L.control({position:"topright"});
    reset.onAdd = () => {
        const button = L.DomUtil.create("button","run-fit");
        button.type = "button";
        button.textContent = "Übersicht";
        L.DomEvent.disableClickPropagation(button);
        button.onclick = fit;
        return button;
    };
    reset.addTo(map);
    let visible = element.clientWidth > 0;
    const resize = new ResizeObserver(() => {
        map.invalidateSize({animate:false});
        if (!visible && element.clientWidth) fit();
        visible = element.clientWidth > 0;
    });
    resize.observe(element);
    const cleanup = new MutationObserver(() => {
        if (!element.isConnected) { cleanup.disconnect(); resize.disconnect(); gps.stop(); map.remove(); }
    });
    cleanup.observe(document.body,{childList:true,subtree:true});

    return {
        update(stops, current, filter, picking, editing, pin) {
            placing = picking;
            element.classList.toggle("placing",picking);
            markers.clearLayers();
            extent = L.latLngBounds([]);
            const points = new Map();
            for (const stop of stops) {
                const key = stop.lat + "," + stop.lng;
                if (!points.has(key)) points.set(key, []);
                points.get(key).push(stop);
                extent.extend([stop.lat,stop.lng]);
            }
            let focus;
            for (const group of points.values()) {
                const index = group.findIndex(s => s.id === current);
                const stop = group[Math.max(index,0)];
                const center = [stop.lat,stop.lng];
                const active = index >= 0;
                if (active) focus = center;
                const marker = L.circleMarker(center, {radius:active ? 13 : 8, weight:active ? 4 : 2,
                    color:active ? "#191f2a" : "#fff", fillColor:stop.color, fillOpacity:1}).addTo(markers);
                const text = document.createElement("span");
                text.textContent = stop.label + (group.length > 1 ? " · " + group.length + " Stopps" : "");
                if (active || !L.Browser.touch) marker.bindTooltip(text,{permanent:active, direction:"top", offset:[0,-12]});
                marker.on("click", event => {
                    if (placing) place(event);
                    else if (!editing) receiver.invokeMethodAsync("SelectStop",group[(index+1)%group.length].id);
                });
                if (active) selected = marker;
            }
            if (editing && pin) {
                focus = [pin.lat, pin.lng];
                extent.extend(focus);
                selected = L.circleMarker(focus, { radius:11, fillOpacity:1, color:"#fff", fillColor:"#08744e", weight:3 })
                    .addTo(markers).bindTooltip("Ablageort", {permanent:true, direction:"top", offset:[0,-10]});
            }
            gps.target(focus);
            if (previous !== filter && element.clientWidth) fit();
            if (focus && element.clientWidth) {
                const position = map.latLngToContainerPoint(focus);
                const size = map.getSize();
                if (position.x < 94 || position.x > size.x-94 || position.y < 76 || position.y > size.y-40)
                    map.panTo(focus);
            }
            previous = filter;
            if (focus) selected.bringToFront();
        }
    };
}

// Die lokale Standortanzeige bleibt unabhängig von der getrennten Fahrzeugfreigabe.
function vehicleLocation(map) {
    const control = L.control({position:"topright"});
    const button = L.DomUtil.create("button","run-fit crew-locate");
    button.type = "button";
    button.textContent = "Standort";
    button.setAttribute("aria-pressed","false");
    control.onAdd = () => button;
    control.addTo(map);
    L.DomEvent.disableClickPropagation(button);

    const message = L.control({position:"bottomleft"});
    const status = L.DomUtil.create("div","crew-distance");
    status.setAttribute("role","status");
    message.onAdd = () => status;
    message.addTo(map);
    let watch = null, point, accuracy, target, center;
    const drawings = L.layerGroup().addTo(map);
    function report() {
        if (!point) return;
        const distance = target ? Math.round(point.distanceTo(target)) : null;
        status.textContent = (distance == null ? "Mein Standort" : distance + " m Luftlinie zum Ziel")
            + " · GPS ±" + accuracy + " m";
    }
    function stop() {
        if (watch !== null) navigator.geolocation.clearWatch(watch);
        watch = null;
        point = null;
        drawings.clearLayers();
        button.textContent = "Standort";
        button.setAttribute("aria-pressed","false");
        status.textContent = "";
    }
    button.onclick = () => {
        if (watch !== null) { stop(); return; }
        if (!window.isSecureContext || !navigator.geolocation) {
            status.textContent = "Standort erfordert HTTPS und GPS-Freigabe.";
            return;
        }
        status.textContent = "Standort wird ermittelt …";
        button.setAttribute("aria-pressed","true");
        button.textContent = "GPS aus";
        center = true;
        watch = navigator.geolocation.watchPosition(({coords}) => {
            if (watch === null) return;
            point = L.latLng(coords.latitude,coords.longitude);
            accuracy = Math.ceil(coords.accuracy);
            drawings.clearLayers();
            if (!L.latLngBounds(bounds).contains(point)) {
                point = null;
                status.textContent = "Standort außerhalb der Karte.";
                return;
            }
            L.circle(point,{radius:accuracy,fillOpacity:.11,weight:1,color:"#2164db",interactive:false}).addTo(drawings);
            L.circleMarker(point,{radius:8,weight:3,fillColor:"#1461e1",fillOpacity:1,color:"#fff",interactive:false}).addTo(drawings);
            if (center) {
                if (target) map.fitBounds([point,target],{padding:[50,75],maxZoom:18});
                else map.setView(point,17);
                center = false;
            }
            report();
        }, error => {
            stop();
            status.textContent = error.code === 1 ? "Standort nicht freigegeben." : "Standort nicht verfügbar.";
        }, {enableHighAccuracy:true,maximumAge:5000,timeout:15000});
    };
    return {stop,target(value) { target = value; report(); }};
}
