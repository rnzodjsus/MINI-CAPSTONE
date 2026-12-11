/* Lokomove route map — geocodes the pickup/drop-off addresses with Nominatim,
   then draws the driving route from the public OSRM router on a Leaflet map.
   Free services, no API key. Leaflet must be loaded before this file. */
(function () {
    'use strict';

    var GEO_URL = 'https://nominatim.openstreetmap.org/search';
    var OSRM_URL = 'https://router.project-osrm.org/route/v1/driving/';
    var GEO_GAP_MS = 1200; // Nominatim allows at most one request per second.

    var geoCache = new Map();
    var geoChain = Promise.resolve();
    var lastGeoAt = 0;
    var mapStates = new WeakMap();

    function wait(ms) {
        return new Promise(function (resolve) { setTimeout(resolve, ms); });
    }

    function addressQueries(address) {
        var clean = (address || '').trim();
        if (!clean) return [];
        var hasCountry = /philippines/i.test(clean);
        var withCountry = function (q) { return hasCountry ? q : q + ', Philippines'; };

        var queries = [withCountry(clean)];
        var parts = clean.split(',').map(function (p) { return p.trim(); }).filter(Boolean);
        // If the exact street address is not on OpenStreetMap, relax to the barangay/town.
        for (var take = Math.min(3, parts.length - 1); take >= 2; take--) {
            var tail = withCountry(parts.slice(parts.length - take).join(', '));
            if (queries.indexOf(tail) < 0) queries.push(tail);
        }
        if (!hasCountry && /bulacan/i.test(clean)) {
            var town = /pandi/i.test(clean) ? 'Pandi, Bulacan, Philippines' : 'Bulacan, Philippines';
            if (queries.indexOf(town) < 0) queries.push(town);
        }
        return queries;
    }

    function queuedGeocode(queries) {
        if (!queries.length) return Promise.resolve(null);
        var key = queries.join('|').toLowerCase();
        if (geoCache.has(key)) return geoCache.get(key);

        var request = geoChain.then(async function () {
            for (var i = 0; i < queries.length; i++) {
                var gap = GEO_GAP_MS - (Date.now() - lastGeoAt);
                if (gap > 0) await wait(gap);
                lastGeoAt = Date.now();
                try {
                    var url = GEO_URL + '?format=jsonv2&limit=1&accept-language=en&q=' + encodeURIComponent(queries[i]);
                    var response = await fetch(url, { headers: { Accept: 'application/json' } });
                    if (!response.ok) continue;
                    var hits = await response.json();
                    if (Array.isArray(hits) && hits.length) {
                        var lat = parseFloat(hits[0].lat);
                        var lon = parseFloat(hits[0].lon);
                        if (Number.isFinite(lat) && Number.isFinite(lon)) {
                            return { lat: lat, lon: lon, approximate: i > 0 };
                        }
                    }
                } catch (err) {
                    // fall through to the next fallback query
                }
            }
            return null;
        });

        geoChain = request.catch(function () { return null; });
        geoCache.set(key, request);
        return request;
    }

    async function fetchRoute(from, to) {
        var url = OSRM_URL + from.lon + ',' + from.lat + ';' + to.lon + ',' + to.lat +
            '?overview=full&geometries=geojson';
        try {
            var response = await fetch(url);
            if (!response.ok) return null;
            var data = await response.json();
            var route = data && data.routes && data.routes[0];
            if (!route || !route.geometry || !Array.isArray(route.geometry.coordinates)) return null;
            return { distance: route.distance, duration: route.duration, coordinates: route.geometry.coordinates };
        } catch (err) {
            return null;
        }
    }

    function formatDistance(meters) {
        return meters >= 1000 ? (meters / 1000).toFixed(1) + ' km' : Math.round(meters) + ' m';
    }

    function formatDuration(seconds) {
        var mins = Math.max(1, Math.round(seconds / 60));
        if (mins < 60) return mins + ' min';
        var hrs = Math.floor(mins / 60);
        var rest = mins % 60;
        return rest === 0 ? hrs + ' hr' : hrs + ' hr ' + rest + ' min';
    }

    function pin(className, icon) {
        return L.divIcon({
            className: 'loko-map-pin',
            html: '<span class="loko-map-marker ' + className + '"><i class="bi ' + icon + '"></i></span>',
            iconSize: [30, 30],
            iconAnchor: [15, 15]
        });
    }

    function liveChip(el, text, off) {
        var bar = el.querySelector('.loko-map-bar');
        if (!bar) return;
        var chip = bar.querySelector('.loko-map-live');
        if (!chip) {
            chip = document.createElement('span');
            chip.className = 'loko-map-live';
            chip.innerHTML = '<span class="loko-map-live-dot"></span><span></span>';
            bar.appendChild(chip);
        }
        var label = chip.querySelector('span:last-child');
        if (label) label.textContent = text;
        chip.classList.toggle('off', !!off);
    }

    // Draws/moves the rider's live GPS dot. Safe to call before the map is ready —
    // the last fix is queued and applied once Leaflet is initialized.
    function applyRiderLocation(el, lat, lon, accuracy) {
        if (!el || !Number.isFinite(lat) || !Number.isFinite(lon)) return;
        el._riderAt = Date.now();

        var state = mapStates.get(el);
        if (!state) {
            el._pendingRider = { lat: lat, lon: lon, accuracy: accuracy };
            liveChip(el, 'Live rider');
            return;
        }

        var map = state.map;
        var ll = [lat, lon];
        var radius = Number.isFinite(accuracy) && accuracy > 0 ? Math.min(accuracy, 300) : 0;

        function drawAccuracy() {
            state.accuracy = L.circle(ll, {
                radius: radius, color: '#2563EB', weight: 1, opacity: 0.5,
                fillColor: '#3B82F6', fillOpacity: 0.12
            }).addTo(map);
        }

        if (!state.rider) {
            if (radius) drawAccuracy();
            state.rider = L.marker(ll, {
                icon: pin('rider', 'bi-scooter'),
                zIndexOffset: 1000,
                title: 'Lokomove rider'
            }).addTo(map).bindTooltip('Lokomove rider', { direction: 'top', offset: [0, -14] });
        } else {
            state.rider.setLatLng(ll);
            if (state.accuracy && radius) {
                state.accuracy.setLatLng(ll);
                state.accuracy.setRadius(radius);
            } else if (state.accuracy) {
                map.removeLayer(state.accuracy);
                state.accuracy = null;
            } else if (radius) {
                drawAccuracy();
            }
            if (!map.getBounds().contains(ll)) map.panTo(ll);
        }
        liveChip(el, 'Live rider');
    }

    // Follows the rider only when the dot leaves the visible area, so the route stays in view.
    setInterval(function () {
        document.querySelectorAll('[data-route-map]').forEach(function (el) {
            if (el._riderAt && Date.now() - el._riderAt > 90000) {
                var seen = new Date(el._riderAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
                liveChip(el, 'Last seen ' + seen, true);
            }
        });
    }, 30000);

    function initMap(el) {
        if (el.dataset.mapReady === '1' || !window.L) return;
        el.dataset.mapReady = '1';

        var canvas = el.querySelector('.loko-map-canvas');
        var summary = el.querySelector('[data-map-summary]');
        var setSummary = function (html) { if (summary) summary.innerHTML = html; };
        var fromAddress = (el.dataset.from || '').trim();
        var toAddress = (el.dataset.to || '').trim();
        if (!canvas || !fromAddress || !toAddress) {
            setSummary('<i class="bi bi-exclamation-circle me-1"></i>Route map unavailable — the address is missing.');
            return;
        }

        var fromLabel = el.dataset.fromLabel || 'Pickup';
        var toLabel = el.dataset.toLabel || 'Drop-off';
        var fromIcon = el.dataset.fromIcon || 'bi-geo-alt-fill';
        var toIcon = el.dataset.toIcon || 'bi-geo-alt-fill';

        var map = L.map(canvas, { scrollWheelZoom: false });
        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a> contributors'
        }).addTo(map);
        map.setView([14.86, 120.96], 11);

        mapStates.set(el, { map: map, rider: null, accuracy: null });
        if (el._pendingRider) {
            var pending = el._pendingRider;
            el._pendingRider = null;
            applyRiderLocation(el, pending.lat, pending.lon, pending.accuracy);
        }

        Promise.all([queuedGeocode(addressQueries(fromAddress)), queuedGeocode(addressQueries(toAddress))])
            .then(async function (points) {
                var from = points[0];
                var to = points[1];
                if (!from || !to) {
                    setSummary('<i class="bi bi-exclamation-circle me-1"></i>We could not locate ' +
                        (!from ? fromLabel : toLabel) + ' on the map.');
                    return;
                }

                L.marker([from.lat, from.lon], { icon: pin('pickup', fromIcon), title: fromLabel })
                    .addTo(map).bindTooltip(fromLabel, { direction: 'top', offset: [0, -14] });
                L.marker([to.lat, to.lon], { icon: pin('dropoff', toIcon), title: toLabel })
                    .addTo(map).bindTooltip(toLabel, { direction: 'top', offset: [0, -14] });

                var bounds = [[from.lat, from.lon], [to.lat, to.lon]];
                var approx = from.approximate || to.approximate ? 'Approx. area • ' : '';
                var route = await fetchRoute(from, to);
                if (route) {
                    L.polyline(route.coordinates.map(function (c) { return [c[1], c[0]]; }),
                        { color: '#0F5C54', weight: 4, opacity: 0.9 }).addTo(map);
                    setSummary(route.distance < 50
                        ? '<i class="bi bi-pin-map me-1"></i>Pickup and drop-off are in the same area.'
                        : '<i class="bi bi-signpost-2 me-1"></i>' + approx + formatDistance(route.distance) +
                          ' • approx. ' + formatDuration(route.duration) + ' ride');
                } else {
                    L.polyline(bounds, { color: '#EA580C', weight: 3, opacity: 0.8, dashArray: '6 6' }).addTo(map);
                    setSummary('<i class="bi bi-signpost-split me-1"></i>Road route unavailable — showing the direct line.');
                }
                map.fitBounds(bounds, { padding: [28, 28] });
                setTimeout(function () { map.invalidateSize(); }, 120);
            })
            .catch(function () {
                setSummary('<i class="bi bi-exclamation-circle me-1"></i>Route map could not be loaded.');
            });
    }

    function initAll() {
        document.querySelectorAll('[data-route-map]').forEach(initMap);
    }

    window.initRouteMaps = initAll;
    window.LokoRouteMap = {
        init: initAll,
        applyRiderLocation: applyRiderLocation,
        markLive: function (el, text, off) { liveChip(el, text || 'Live rider', off); }
    };
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initAll);
    } else {
        initAll();
    }
})();
