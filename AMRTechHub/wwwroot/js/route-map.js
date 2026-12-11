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
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initAll);
    } else {
        initAll();
    }
})();
