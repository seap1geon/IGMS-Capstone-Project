// Garden location for the FarmManager "Thêm/Sửa vườn" modal. Free stack, no API key:
// Leaflet + OpenStreetMap / Esri imagery tiles, address lookups through the WebAdmin server
// (OpenStreetMap Nominatim, see GardenGeocodingService).
//
// Two things are kept apart on purpose:
//   - the ADDRESS is what the manager types to describe the garden; it is never overwritten,
//     lookups only suggest an address when the field is empty or the manager accepts it;
//   - the COORDINATES are the real position, used by "Mở Google Maps" and "Chỉ đường".
// Ways to get coordinates:
//   - "Kiểm tra địa chỉ": geocodes the typed address and reports how far it matched (house, street, hamlet, commune).
//   - "Vị trí hiện tại": browser GPS; when the accuracy is worse than 50 m the map opens to correct the pin.
//   - "Chọn trên bản đồ": a separate large map dialog with search, a centre pin and "Vị trí của tôi".
(() => {
    'use strict';

    const root = document.getElementById('gardenLocationPicker');
    if (!root) return;

    const form = root.closest('form');
    const gardenModalElement = document.getElementById('gardenModal');
    const mapModalElement = document.getElementById('gardenMapModal');
    const geocodeUrl = root.dataset.geocodeUrl;
    const reverseUrl = root.dataset.reverseUrl;
    const defaultCenter = [
        Number.parseFloat(root.dataset.defaultLat) || 15.0624,
        Number.parseFloat(root.dataset.defaultLng) || 107.9781
    ];
    // Must match GardenLocationRules in IGMS.Application.
    const vietnamBounds = { minLat: 8.0, maxLat: 23.5, minLng: 102.0, maxLng: 110.5 };
    const gpsPreciseMeters = 50;
    const osmCredit = ' (dữ liệu © OpenStreetMap)';

    const levels = {
        house: { label: 'số nhà', zoom: 18, note: 'theo số nhà' },
        street: { label: 'tên đường', zoom: 17, note: 'gần đúng: một điểm trên tên đường' },
        hamlet: { label: 'thôn/khu', zoom: 16, note: 'gần đúng: tâm thôn/khu' },
        commune: { label: 'xã/phường', zoom: 14, note: 'gần đúng: tâm xã/phường' },
        province: { label: 'tỉnh/thành', zoom: 10, note: 'rất gần đúng: tâm tỉnh/thành' }
    };
    const levelOf = result => levels[result.matchLevel] || levels.commune;

    const els = {
        location: document.getElementById('gardenLocation'),
        verify: document.getElementById('gardenLocationVerify'),
        results: document.getElementById('gardenSearchResults'),
        status: document.getElementById('gardenLocationStatus'),
        gps: document.getElementById('gardenUseGps'),
        openMap: document.getElementById('gardenOpenMapPicker'),
        coordsText: document.getElementById('gardenCoordsText'),
        manual: document.getElementById('gardenManualCoords'),
        manualPanel: document.getElementById('gardenManualPanel'),
        clear: document.getElementById('gardenClearCoords'),
        open: document.getElementById('gardenOpenInMaps'),
        directions: document.getElementById('gardenDirections'),
        lat: document.getElementById('gardenLatitude'),
        lng: document.getElementById('gardenLongitude'),
        // map dialog
        mapSearch: document.getElementById('gardenMapSearch'),
        mapSearchButton: document.getElementById('gardenMapSearchButton'),
        mapResults: document.getElementById('gardenMapResults'),
        map: document.getElementById('gardenMap'),
        mapHint: document.getElementById('gardenMapHint'),
        mapLocate: document.getElementById('gardenMapLocate'),
        mapCoords: document.getElementById('gardenMapCoords'),
        mapAddress: document.getElementById('gardenMapAddress'),
        mapConfirm: document.getElementById('gardenMapConfirm')
    };
    const defaultMapHint = els.mapHint.textContent;

    const state = {
        addressAutoFilled: false,
        coordsNote: '',
        reverseToken: 0,
        submitting: false,
        // map dialog
        map: null,
        accuracyCircle: null,
        mapRequest: null,
        mapAddress: null,
        mapReverseTimer: 0,
        mapReverseToken: 0,
        returningFromMap: false,
        confirmedFromMap: null
    };

    const gardenModal = () => bootstrap.Modal.getOrCreateInstance(gardenModalElement);
    const mapModal = () => bootstrap.Modal.getOrCreateInstance(mapModalElement);

    // ---------------------------------------------------------------- helpers

    function parseCoordinate(text) {
        const value = (text || '').trim().replace(',', '.');
        if (!value) return null;
        if (!/^-?\d{1,3}(\.\d+)?$/.test(value)) return Number.NaN;
        return Number(value);
    }

    function readCoords() {
        const lat = parseCoordinate(els.lat.value);
        const lng = parseCoordinate(els.lng.value);
        const valid = lat !== null && lng !== null && !Number.isNaN(lat) && !Number.isNaN(lng);
        return { lat, lng, has: valid, empty: lat === null && lng === null };
    }

    function validateCoords(lat, lng) {
        if (lat < -90 || lat > 90) return 'Vĩ độ phải nằm trong khoảng -90 đến 90.';
        if (lng < -180 || lng > 180) return 'Kinh độ phải nằm trong khoảng -180 đến 180.';
        if (lat < vietnamBounds.minLat || lat > vietnamBounds.maxLat || lng < vietnamBounds.minLng || lng > vietnamBounds.maxLng) {
            return 'Tọa độ nằm ngoài lãnh thổ Việt Nam. Hãy kiểm tra lại (có thể đã đảo ngược vĩ độ và kinh độ).';
        }
        return null;
    }

    function formatCoords(lat, lng) {
        return `${lat.toFixed(6)}, ${lng.toFixed(6)}`;
    }

    function samePoint(a, lat, lng) {
        return a && Math.abs(a.lat - lat) < 1e-6 && Math.abs(a.lng - lng) < 1e-6;
    }

    function toneClass(kind) {
        return { ok: 'text-success', warn: 'text-warning-emphasis', error: 'text-danger', info: 'text-muted' }[kind] || 'text-muted';
    }

    /** Status line under the address. Extra nodes (buttons) are appended after the text. */
    function setStatus(kind, text, ...extra) {
        els.status.className = `small mt-2 ${toneClass(kind)}`;
        els.status.replaceChildren(document.createTextNode(text), ...extra.flatMap(node => [document.createTextNode(' '), node]));
    }

    function linkButton(text, onClick) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'btn btn-link btn-sm p-0 align-baseline';
        button.textContent = text;
        button.addEventListener('click', onClick);
        return button;
    }

    function mapsSearchUrl(query) {
        return `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(query)}`;
    }

    function mapsDirectionsUrl(destination) {
        return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(destination)}&travelmode=driving`;
    }

    /** Refreshes the coordinate summary line and the Google Maps links. */
    function refreshSummary() {
        const coords = readCoords();
        els.clear.classList.toggle('d-none', coords.empty);
        els.coordsText.textContent = coords.has
            ? `Tọa độ: ${formatCoords(coords.lat, coords.lng)}${state.coordsNote ? ` · ${state.coordsNote}` : ''}`
            : coords.empty ? 'Chưa có tọa độ' : 'Tọa độ đang nhập chưa hợp lệ';

        const address = els.location.value.trim();
        const query = coords.has ? `${coords.lat},${coords.lng}` : address;
        for (const [link, build] of [[els.open, mapsSearchUrl], [els.directions, mapsDirectionsUrl]]) {
            if (query) {
                link.href = build(query);
                link.classList.remove('d-none');
            } else {
                link.removeAttribute('href');
                link.classList.add('d-none');
            }
        }
        els.directions.title = coords.has
            ? `Chỉ đường tới đúng tọa độ ${formatCoords(coords.lat, coords.lng)}; Google Maps sẽ dừng ở đoạn đường gần vườn nhất.`
            : 'Chưa có tọa độ: Google Maps sẽ tìm theo địa chỉ chữ nên có thể lệch.';
    }

    function setCoords(lat, lng, note) {
        els.lat.value = lat.toFixed(6);
        els.lng.value = lng.toFixed(6);
        state.coordsNote = note || '';
        refreshSummary();
    }

    function clearCoords() {
        els.lat.value = '';
        els.lng.value = '';
        state.coordsNote = '';
        refreshSummary();
    }

    function setAddress(address) {
        els.location.value = address;
        state.addressAutoFilled = true;
        refreshSummary();
    }

    function showManualPanel(show) {
        els.manualPanel.classList.toggle('d-none', !show);
        els.manual.setAttribute('aria-expanded', String(show));
    }

    function renderResults(container, results, onPick) {
        container.replaceChildren(...results.map(result => {
            const item = document.createElement('button');
            item.type = 'button';
            item.className = 'list-group-item list-group-item-action small d-flex align-items-start gap-2';
            const icon = document.createElement('i');
            icon.className = 'bi bi-geo-alt text-danger mt-1';
            const text = document.createElement('span');
            text.textContent = result.address;
            const badge = document.createElement('span');
            badge.className = `badge border ms-auto ${result.matchLevel === 'house' ? 'text-bg-success' : 'text-bg-light'}`;
            badge.textContent = `khớp tới ${levelOf(result).label}`;
            item.append(icon, text, badge);
            item.addEventListener('click', () => onPick(result));
            return item;
        }));
        container.classList.toggle('d-none', results.length === 0);
    }

    function hideResults(container) {
        container.replaceChildren();
        container.classList.add('d-none');
    }

    // ---------------------------------------------------------------- server lookups (OpenStreetMap)

    async function fetchJson(url) {
        const response = await fetch(url, { headers: { Accept: 'application/json' } });
        if (response.status === 404) return null;
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        return response.json();
    }

    /** Up to 5 matches: [{ latitude, longitude, address, matchLevel }]. Empty when nothing matches. */
    async function searchAddress(address) {
        const data = await fetchJson(`${geocodeUrl}?q=${encodeURIComponent(address)}`);
        return data?.results || [];
    }

    /** { address, hasHouseNumber } at a point, or null. */
    async function reverseLookup(lat, lng) {
        const data = await fetchJson(`${reverseUrl}?lat=${encodeURIComponent(lat)}&lng=${encodeURIComponent(lng)}`);
        return data?.address ? { address: data.address, hasHouseNumber: Boolean(data.hasHouseNumber) } : null;
    }

    /**
     * After coordinates change: fill the address only when the field is empty (or was filled by us);
     * otherwise show it as a suggestion and keep what the manager typed.
     */
    async function suggestAddressFromCoords(lat, lng, prefix, known) {
        const token = ++state.reverseToken;
        const keepTyped = () => els.location.value.trim() && !state.addressAutoFilled;
        try {
            let found = known;
            if (!found) {
                setStatus('info', `${prefix} Đang tra địa chỉ…`);
                found = await reverseLookup(lat, lng);
            }
            if (token !== state.reverseToken) return;
            if (!found) {
                setStatus(keepTyped() ? 'info' : 'warn', keepTyped()
                    ? ''
                    : 'Điểm này chưa có địa chỉ trên bản đồ, hãy tự nhập (ví dụ: Thôn 2, xã Trà Linh, Đà Nẵng).');
                return;
            }
            if (!keepTyped()) {
                // Address filled from the map: no message, the field itself shows the result.
                setAddress(found.address);
                setStatus('info', '');
                return;
            }
            if (found.address.trim().toLowerCase() === els.location.value.trim().toLowerCase()) {
                setStatus('info', '');
                return;
            }
            setStatus('info', `Gợi ý theo vị trí: “${found.address}”.`,
                linkButton('Dùng địa chỉ này', () => {
                    setAddress(found.address);
                    setStatus('info', '');
                }));
        } catch (error) {
            if (token !== state.reverseToken) return;
            console.warn('IGMS: reverse lookup failed', error);
            setStatus('warn', 'Chưa tra được địa chỉ tự động, bạn hãy nhập tay.');
        }
    }

    // ---------------------------------------------------------------- form actions

    function adjustOnMapButton(lat, lng, zoom) {
        return linkButton('Chỉnh trên bản đồ', () => openMapPicker({ lat, lng, zoom }));
    }

    /** Takes coordinates from a geocoding result. The typed address is kept. */
    function applyFormResult(result) {
        hideResults(els.results);
        const level = levelOf(result);
        setCoords(result.latitude, result.longitude, level.note);
        const adjust = adjustOnMapButton(result.latitude, result.longitude, level.zoom);
        const found = `“${result.address}”`;
        switch (result.matchLevel) {
            case 'house':
                setStatus('ok', `Địa chỉ hợp lệ, khớp tới số nhà: ${found}. Đã lấy tọa độ.`);
                break;
            case 'street':
                setStatus('warn', `Chỉ khớp tới tên đường: ${found} (bản đồ chưa có số nhà). Tọa độ là gần đúng.`, adjust);
                break;
            case 'hamlet':
                setStatus('warn', `Chỉ khớp tới thôn/khu: ${found}. Tọa độ là gần đúng.`, adjust);
                break;
            case 'province':
                setStatus('warn', `Chỉ khớp tới tỉnh/thành: ${found}. Vị trí quá rộng.`, adjust);
                break;
            default:
                setStatus('warn', `Chỉ khớp tới xã/phường: ${found} (thôn, số nhà chưa có trên bản đồ). Tọa độ là tâm xã.`, adjust);
        }
    }

    /**
     * "Kiểm tra địa chỉ". One match and no coordinates yet: taken directly.
     * Several matches, or coordinates already set: the manager picks from the list.
     */
    async function verifyAddress() {
        const address = els.location.value.trim();
        hideResults(els.results);
        if (address.length < 3) {
            setStatus('error', 'Hãy nhập địa chỉ (ít nhất 3 ký tự) rồi bấm Kiểm tra.');
            els.location.focus();
            return { status: 'invalid' };
        }

        setStatus('info', 'Đang kiểm tra địa chỉ…');
        els.verify.disabled = true;
        try {
            const results = await searchAddress(address);
            if (results.length === 0) {
                setStatus('error', 'Không tìm thấy địa chỉ. Hãy ghi rõ xã và tỉnh/thành mới (ví dụ: “Trà Linh, Đà Nẵng”).',
                    linkButton('Chọn trên bản đồ', () => openMapPicker({})));
                return { status: 'not-found' };
            }
            const hasCoords = readCoords().has;
            if (results.length === 1 && !hasCoords) {
                applyFormResult(results[0]);
                return { status: 'applied', result: results[0] };
            }
            renderResults(els.results, results, applyFormResult);
            setStatus('info', hasCoords
                ? 'Địa chỉ hợp lệ. Vườn đã có tọa độ; chỉ chọn kết quả bên dưới nếu muốn thay tọa độ.'
                : `Tìm thấy ${results.length} kết quả, hãy chọn kết quả đúng nhất:`);
            return { status: 'choose' };
        } catch (error) {
            console.warn('IGMS: address lookup failed', error);
            setStatus('warn', 'Dịch vụ tra địa chỉ chưa phản hồi, hãy thử lại sau ít giây.');
            return { status: 'unavailable' };
        } finally {
            els.verify.disabled = false;
        }
    }

    function requestGps(onSuccess, onError) {
        if (!navigator.geolocation) {
            onError('Trình duyệt không hỗ trợ lấy vị trí.');
            return;
        }
        if (!window.isSecureContext) {
            onError('Trình duyệt chỉ cho lấy vị trí trên trang HTTPS hoặc localhost.');
            return;
        }
        navigator.geolocation.getCurrentPosition(position => {
            const { latitude: lat, longitude: lng, accuracy } = position.coords;
            const error = validateCoords(lat, lng);
            if (error) onError(`Vị trí hiện tại (${formatCoords(lat, lng)}): ${error}`);
            else onSuccess(lat, lng, accuracy);
        }, error => {
            const messages = {
                1: 'Bạn đã chặn quyền truy cập vị trí. Hãy cho phép trong cài đặt trình duyệt rồi thử lại.',
                2: 'Không xác định được vị trí hiện tại.',
                3: 'Hết thời gian chờ lấy vị trí. Hãy thử lại ở nơi có tín hiệu tốt hơn.'
            };
            onError(messages[error.code] || 'Không lấy được vị trí hiện tại.');
        }, { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 });
    }

    /** "Vị trí hiện tại": precise GPS is taken directly; an imprecise one opens the map to correct the pin. */
    function useCurrentPosition() {
        hideResults(els.results);
        setStatus('info', 'Đang lấy vị trí hiện tại…');
        els.gps.disabled = true;
        requestGps((lat, lng, accuracy) => {
            els.gps.disabled = false;
            const accuracyText = `±${Math.round(accuracy)} m`;
            setCoords(lat, lng, `GPS ${accuracyText}`);
            if (accuracy > gpsPreciseMeters) {
                setStatus('warn', `Vị trí hiện tại sai số ${accuracyText}, hãy chỉnh ghim trên bản đồ.`);
                openMapPicker({ lat, lng, zoom: 18, accuracy, hint: `Sai số GPS ${accuracyText} (vòng tròn xanh). Kéo bản đồ để ghim đỏ nằm đúng vị trí vườn, rồi bấm “Dùng vị trí này”.` });
                return;
            }
            suggestAddressFromCoords(lat, lng, 'Đã lấy tọa độ.');
        }, message => {
            els.gps.disabled = false;
            setStatus('error', message);
        });
    }

    /** Manual entry; also accepts a pasted pair such as "15.964400, 108.254738" in the latitude box. */
    function onManualCoordsChanged() {
        const pair = els.lat.value.match(/^\s*(-?\d{1,3}\.\d+)\s*[,;\s]\s*(-?\d{1,3}\.\d+)\s*$/);
        if (pair) {
            els.lat.value = pair[1];
            els.lng.value = pair[2];
        }

        const coords = readCoords();
        if (coords.empty) {
            clearCoords();
            setStatus('info', 'Đã bỏ tọa độ.');
            return;
        }
        if (!coords.has) {
            refreshSummary();
            if (els.lat.value.trim() && els.lng.value.trim()) {
                setStatus('error', 'Tọa độ phải là số thập phân, ví dụ 15.0624 và 107.9781.');
            }
            return;
        }
        const error = validateCoords(coords.lat, coords.lng);
        if (error) {
            refreshSummary();
            setStatus('error', error);
            return;
        }
        setCoords(coords.lat, coords.lng, 'nhập tay');
        suggestAddressFromCoords(coords.lat, coords.lng, 'Đã cập nhật tọa độ.');
    }

    // ---------------------------------------------------------------- map dialog

    /**
     * Opens the map dialog. Bootstrap cannot stack modals, so the garden form is hidden while the map
     * is open and shown again afterwards; everything typed in the form stays in place.
     * request: { lat, lng, zoom, accuracy, hint }; empty = saved coordinates, else a search for the typed address.
     */
    function openMapPicker(request) {
        state.mapRequest = request || {};
        state.returningFromMap = true;
        gardenModalElement.addEventListener('hidden.bs.modal', () => mapModal().show(), { once: true });
        gardenModal().hide();
    }

    function ensureMap() {
        if (state.map) return true;
        if (!window.L) {
            els.mapHint.className = 'alert alert-warning small py-2 px-3 mt-2 mb-0';
            els.mapHint.textContent = 'Không tải được thư viện bản đồ (kiểm tra kết nối Internet).';
            return false;
        }

        // Zoom keeps the centre fixed, so the centre pin never drifts while zooming.
        const map = L.map(els.map, {
            center: defaultCenter,
            zoom: 11,
            scrollWheelZoom: 'center',
            doubleClickZoom: 'center',
            touchZoom: 'center'
        });
        const satellite = L.layerGroup([
            L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', {
                maxZoom: 19,
                maxNativeZoom: 18,
                attribution: 'Ảnh vệ tinh © Esri, Maxar, Earthstar Geographics'
            }),
            L.tileLayer('https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}', {
                maxZoom: 19,
                maxNativeZoom: 18
            })
        ]);
        const streets = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a> contributors'
        });
        satellite.addTo(map);
        L.control.layers({ 'Vệ tinh': satellite, 'Bản đồ': streets }, null, { position: 'topright' }).addTo(map);
        L.control.scale({ imperial: false }).addTo(map);

        map.on('click', event => map.panTo(event.latlng));
        map.on('move', updateMapCoords);
        map.on('moveend', scheduleMapReverse);
        state.map = map;
        return true;
    }

    function updateMapCoords() {
        const center = state.map.getCenter();
        els.mapCoords.textContent = formatCoords(center.lat, center.lng);
    }

    /** Address near the pin, looked up ~0.9 s after the map stops moving (one request per stop). */
    function scheduleMapReverse() {
        updateMapCoords();
        window.clearTimeout(state.mapReverseTimer);
        const token = ++state.mapReverseToken;
        state.mapAddress = null;
        els.mapAddress.textContent = 'Đang tra địa chỉ gần ghim…';
        state.mapReverseTimer = window.setTimeout(async () => {
            const center = state.map.getCenter();
            try {
                const found = await reverseLookup(center.lat, center.lng);
                if (token !== state.mapReverseToken) return;
                state.mapAddress = found ? { ...found, lat: center.lat, lng: center.lng } : null;
                els.mapAddress.textContent = found
                    ? `Gần: ${found.address}${found.hasHouseNumber ? '' : ' (bản đồ chưa có số nhà tại đây)'}`
                    : 'Điểm này chưa có địa chỉ trên bản đồ.';
            } catch {
                if (token === state.mapReverseToken) els.mapAddress.textContent = 'Chưa tra được địa chỉ gần ghim.';
            }
        }, 900);
    }

    function showAccuracy(lat, lng, accuracy) {
        state.accuracyCircle?.remove();
        state.accuracyCircle = accuracy
            ? L.circle([lat, lng], { radius: accuracy, color: '#0d6efd', weight: 1, fillOpacity: 0.08, interactive: false }).addTo(state.map)
            : null;
    }

    async function searchOnMap(query) {
        const text = (query ?? els.mapSearch.value).trim();
        hideResults(els.mapResults);
        if (text.length < 3) {
            els.mapAddress.textContent = 'Nhập ít nhất 3 ký tự để tìm.';
            return;
        }
        els.mapSearchButton.disabled = true;
        els.mapAddress.textContent = 'Đang tìm…';
        try {
            const results = await searchAddress(text);
            if (results.length === 0) {
                els.mapAddress.textContent = 'Không tìm thấy trên bản đồ. Thử tên xã/phường và tỉnh/thành, hoặc kéo bản đồ tới vị trí.';
                return;
            }
            const goTo = result => {
                state.map.setView([result.latitude, result.longitude], levelOf(result).zoom);
                els.mapHint.textContent = `Đã tới: ${result.address} (khớp tới ${levelOf(result).label}). Kéo bản đồ để ghim đúng vị trí vườn.`;
            };
            goTo(results[0]);
            if (results.length > 1) {
                renderResults(els.mapResults, results, result => {
                    hideResults(els.mapResults);
                    goTo(result);
                });
            }
        } catch (error) {
            console.warn('IGMS: map search failed', error);
            els.mapAddress.textContent = 'Dịch vụ tìm địa chỉ không phản hồi, hãy thử lại.';
        } finally {
            els.mapSearchButton.disabled = false;
        }
    }

    function confirmMapPosition() {
        const center = state.map.getCenter();
        const error = validateCoords(center.lat, center.lng);
        if (error) {
            els.mapAddress.textContent = error;
            return;
        }
        state.confirmedFromMap = {
            lat: center.lat,
            lng: center.lng,
            known: samePoint(state.mapAddress, center.lat, center.lng) ? state.mapAddress : null
        };
        mapModal().hide();
    }

    mapModalElement.addEventListener('shown.bs.modal', () => {
        const request = state.mapRequest || {};
        state.confirmedFromMap = null;
        hideResults(els.mapResults);
        els.mapHint.className = 'small text-muted mt-2';
        els.mapHint.textContent = request.hint || defaultMapHint;
        if (!ensureMap()) return;
        state.map.invalidateSize();

        const coords = readCoords();
        if (Number.isFinite(request.lat) && Number.isFinite(request.lng)) {
            state.map.setView([request.lat, request.lng], request.zoom ?? 17, { animate: false });
            showAccuracy(request.lat, request.lng, request.accuracy);
        } else if (coords.has) {
            state.map.setView([coords.lat, coords.lng], 17, { animate: false });
            showAccuracy(coords.lat, coords.lng, null);
        } else {
            state.map.setView(defaultCenter, 11, { animate: false });
            showAccuracy(0, 0, null);
            const typed = els.location.value.trim();
            els.mapSearch.value = typed;
            if (typed.length >= 3) searchOnMap(typed);
        }
        scheduleMapReverse();
    });

    // Any way of closing the map (confirm, Hủy, ✕, Esc) returns to the garden form.
    mapModalElement.addEventListener('hidden.bs.modal', () => {
        window.clearTimeout(state.mapReverseTimer);
        gardenModal().show();
        const picked = state.confirmedFromMap;
        state.confirmedFromMap = null;
        if (!picked) return;
        setCoords(picked.lat, picked.lng, 'ghim trên bản đồ');
        suggestAddressFromCoords(picked.lat, picked.lng, 'Đã chọn vị trí trên bản đồ.', picked.known);
    });

    els.mapSearchButton.addEventListener('click', () => searchOnMap());
    els.mapSearch.addEventListener('keydown', event => {
        if (event.key !== 'Enter') return;
        event.preventDefault();
        searchOnMap();
    });
    els.mapConfirm.addEventListener('click', confirmMapPosition);
    els.mapLocate.addEventListener('click', () => {
        els.mapLocate.disabled = true;
        els.mapAddress.textContent = 'Đang lấy vị trí hiện tại…';
        requestGps((lat, lng, accuracy) => {
            els.mapLocate.disabled = false;
            state.map.setView([lat, lng], 18);
            showAccuracy(lat, lng, accuracy);
            els.mapHint.textContent = `Sai số GPS ±${Math.round(accuracy)} m (vòng tròn xanh). Kéo bản đồ để ghim đỏ nằm đúng vị trí vườn.`;
        }, message => {
            els.mapLocate.disabled = false;
            els.mapAddress.textContent = message;
        });
    });

    // ---------------------------------------------------------------- form events

    els.verify.addEventListener('click', () => { verifyAddress(); });
    els.gps.addEventListener('click', useCurrentPosition);
    els.openMap.addEventListener('click', () => openMapPicker({}));
    els.manual.addEventListener('click', () => {
        const show = els.manualPanel.classList.contains('d-none');
        showManualPanel(show);
        if (show) els.lat.focus();
    });
    els.clear.addEventListener('click', () => {
        clearCoords();
        setStatus('info', 'Đã xóa tọa độ.');
    });
    els.lat.addEventListener('change', onManualCoordsChanged);
    els.lng.addEventListener('change', onManualCoordsChanged);
    els.location.addEventListener('input', () => {
        state.addressAutoFilled = false;
        hideResults(els.results);
        refreshSummary();
    });
    els.location.addEventListener('keydown', event => {
        if (event.key !== 'Enter') return;
        event.preventDefault();
        verifyAddress();
    });

    gardenModalElement.addEventListener('shown.bs.modal', () => {
        if (state.returningFromMap) {
            // Back from the map dialog: keep everything the manager has done in the form.
            state.returningFromMap = false;
            refreshSummary();
            return;
        }
        state.submitting = false;
        state.addressAutoFilled = false;
        showManualPanel(false);
        hideResults(els.results);
        const coords = readCoords();
        state.coordsNote = coords.has ? 'đã lưu' : '';
        refreshSummary();
        setStatus('info', '');
    });

    // Runs after the elevation check registered earlier on the same form.
    form.addEventListener('submit', async event => {
        if (event.defaultPrevented || state.submitting) return;

        const coords = readCoords();
        if (!coords.empty && !coords.has) {
            event.preventDefault();
            showManualPanel(true);
            setStatus('error', 'Tọa độ chưa hợp lệ: cần đủ vĩ độ và kinh độ dạng số thập phân, hoặc bấm “Xóa”.');
            els.status.scrollIntoView({ block: 'nearest' });
            return;
        }
        if (coords.has) {
            const error = validateCoords(coords.lat, coords.lng);
            if (error) {
                event.preventDefault();
                setStatus('error', error);
                els.status.scrollIntoView({ block: 'nearest' });
            }
            // An empty address is filled on the server from the coordinates.
            return;
        }

        // Address typed but no coordinates yet: check it now and take its coordinates.
        const address = els.location.value.trim();
        if (!address) return;

        event.preventDefault();
        const result = await verifyAddress();
        const submit = () => {
            state.submitting = true;
            form.submit();
        };
        switch (result.status) {
            case 'applied': {
                const match = result.result;
                if (match.matchLevel === 'house') {
                    submit();
                    return;
                }
                const level = levelOf(match);
                if (await window.igmsConfirm({
                    title: 'Tọa độ chỉ là vị trí gần đúng',
                    message: `Địa chỉ chỉ khớp tới ${level.label} (“${match.address}”). Lưu vườn với tọa độ này, hoặc chọn “Chỉnh trên bản đồ” để đặt chính xác. Địa chỉ bạn nhập được giữ nguyên.`,
                    confirmText: 'Lưu với tọa độ này',
                    cancelText: 'Chỉnh trên bản đồ'
                })) {
                    submit();
                } else {
                    openMapPicker({ lat: match.latitude, lng: match.longitude, zoom: level.zoom });
                }
                return;
            }
            case 'choose':
                setStatus('warn', 'Có nhiều kết quả khớp. Hãy chọn một kết quả bên dưới (hoặc chọn trên bản đồ) rồi bấm “Lưu vườn” lại.');
                els.results.scrollIntoView({ block: 'nearest' });
                return;
            case 'unavailable':
                if (await window.igmsConfirm({
                    title: 'Chưa kiểm tra được địa chỉ',
                    message: 'Dịch vụ tra địa chỉ đang không phản hồi. Bạn có thể lưu vườn ngay (chưa có tọa độ) và bổ sung vị trí sau.',
                    confirmText: 'Vẫn lưu vườn',
                    cancelText: 'Để sau'
                })) submit();
                return;
            default:
                els.location.focus();
        }
    });
})();
