(function () {
	"use strict";

	var fmt = window.HardwareMonitorFormat;
	var charts = window.HardwareMonitorCharts;
	var rows = window.HardwareMonitorRows;
	var clamp = fmt.clamp;

	var errorBanner = document.getElementById("runtime-error-banner");
	function reportRuntimeError(err) {
		if (!errorBanner) return;
		var msg =
			err && err.message ? err.message : String(err || "Erro desconhecido");
		errorBanner.textContent =
			"Falha na interface do Monitor de Hardware: " + msg;
		errorBanner.hidden = false;
	}

	function setBanner(message) {
		if (!errorBanner) return;
		errorBanner.textContent = message;
		errorBanner.hidden = !message;
	}

	window.addEventListener("error", function (e) {
		reportRuntimeError(e.error || e.message);
	});
	window.addEventListener("unhandledrejection", function (e) {
		reportRuntimeError(e.reason);
	});

	function collectDom() {
		var byId = function (id) {
			return document.getElementById(id);
		};
		return {
			btnLive: byId("btn-live-toggle"),
			liveStatusText: byId("live-status-text"),
			liveActionIcon: byId("live-action-icon"),
			windowBtns: Array.prototype.slice.call(
				document.querySelectorAll("[data-window]"),
			),
			themeBtns: Array.prototype.slice.call(
				document.querySelectorAll("[data-theme-choice]"),
			),
			cpuLoadPill: byId("cpu-load-pill"),
			cpuUsageVal: byId("cpu-usage-val"),
			cpuTempDot: byId("cpu-temp-dot"),
			cpuTempVal: byId("cpu-temp-val"),
			cpuStage: byId("cpu-chart-stage"),
			cpuCanvas: byId("cpu-canvas"),
			cpuTooltip: byId("cpu-tooltip"),
			cpuTtTime: byId("cpu-tt-time"),
			cpuTtUsage: byId("cpu-tt-usage"),
			cpuTtTemp: byId("cpu-tt-temp"),
			gpuLoadPill: byId("gpu-load-pill"),
			gpuUsageVal: byId("gpu-usage-val"),
			gpuPowerVal: byId("gpu-power-val"),
			gpuTempDot: byId("gpu-temp-dot"),
			gpuTempVal: byId("gpu-temp-val"),
			gpuStage: byId("gpu-chart-stage"),
			gpuCanvas: byId("gpu-canvas"),
			gpuTooltip: byId("gpu-tooltip"),
			gpuTtTime: byId("gpu-tt-time"),
			gpuTtUsage: byId("gpu-tt-usage"),
			gpuTtTemp: byId("gpu-tt-temp"),
			vramUsedText: byId("vram-used-text"),
			vramFreeText: byId("vram-free-text"),
			vramMeterFill: byId("vram-meter-fill"),
			vramProgressbar: byId("vram-progressbar"),
			ramPercentPill: byId("ram-percent-pill"),
			ramUsedPrimary: byId("ram-used-primary"),
			ramTotalSecondary: byId("ram-total-secondary"),
			ramFreeCallout: byId("ram-free-callout"),
			ramMeterFill: byId("ram-meter-fill"),
			ramProgressbar: byId("ram-progressbar"),
			ramScaleLabels: byId("ram-scale-labels"),
			ramTileUsed: byId("ram-tile-used"),
			ramTileUsedPct: byId("ram-tile-used-pct"),
			ramTileFree: byId("ram-tile-free"),
			ramTileFreePct: byId("ram-tile-free-pct"),
			sensorsCountLabel: byId("sensors-count-label"),
			sensorsList: byId("sensors-list"),
			drivesCountLabel: byId("drives-count-label"),
			drivesList: byId("drives-list"),
		};
	}

	function extractHistoryPoint(sample) {
		var live = sample && sample.live ? sample.live : {};
		var temps = live.temps ? live.temps : {};
		return {
			ts: sample.ts,
			cpu: live.cpu !== undefined ? live.cpu : null,
			cpu_temp: temps.cpu !== undefined ? temps.cpu : null,
			gpu: live.gpu !== undefined ? live.gpu : null,
			gpu_temp: temps.gpu !== undefined ? temps.gpu : null,
			gpu_power: live.gpu_power !== undefined ? live.gpu_power : null,
		};
	}

	var MAX_HISTORY_SEC = 900;
	var dom = collectDom();
	var registries = { sensors: {}, drives: {} };
	var state = {
		isPaused: false,
		targetWindowSec: 60,
		displayWindowSec: 60,
		windowAnimStartSec: 60,
		windowAnimStartTime: 0,
		windowAnimating: false,
		themePref:
			document.documentElement.getAttribute("data-theme-pref") || "system",
		resolvedTheme:
			document.documentElement.getAttribute("data-theme") || "dark",
		history: [],
		displayHistory: [],
		sensors: [],
		drives: [],
		live: { cpu: null, gpu: null, gpu_power: null, temps: {} },
		displayLive: null,
		displaySensors: [],
		displayDrives: [],
		sensorSignature: "",
		driveSignature: "",
		lastRamScaleKey: "",
		hover: {
			cpu: { active: false, ratioX: 1, keyOffsetSec: null },
			gpu: { active: false, ratioX: 1, keyOffsetSec: null },
		},
	};

	function drawOne(kind) {
		charts.drawChart(kind, dom, state, MAX_HISTORY_SEC);
	}
	function drawAll() {
		drawOne("cpu");
		drawOne("gpu");
	}
	function renderNow() {
		rows.renderReadouts(dom, state, registries);
	}

	function animateWindow(timestamp) {
		if (!state.windowAnimating) return;
		if (!state.windowAnimStartTime) state.windowAnimStartTime = timestamp;
		var progress = clamp((timestamp - state.windowAnimStartTime) / 280, 0, 1);
		var eased = 1 - Math.pow(1 - progress, 3);
		state.displayWindowSec =
			state.windowAnimStartSec +
			(state.targetWindowSec - state.windowAnimStartSec) * eased;
		drawAll();
		if (progress < 1) {
			requestAnimationFrame(animateWindow);
			return;
		}
		state.displayWindowSec = state.targetWindowSec;
		state.windowAnimating = false;
		drawAll();
	}

	function setTimeWindow(winSec) {
		if (winSec === state.targetWindowSec) return;
		state.targetWindowSec = winSec;
		dom.windowBtns.forEach(function (btn) {
			btn.setAttribute(
				"aria-pressed",
				Number(btn.getAttribute("data-window")) === winSec ? "true" : "false",
			);
		});
		["cpu", "gpu"].forEach(function (k) {
			if (state.hover[k].keyOffsetSec !== null) {
				state.hover[k].keyOffsetSec = clamp(
					state.hover[k].keyOffsetSec,
					0,
					winSec,
				);
			}
		});
		var reduced =
			window.matchMedia &&
			window.matchMedia("(prefers-reduced-motion: reduce)").matches;
		if (reduced) {
			state.displayWindowSec = winSec;
			state.windowAnimating = false;
			drawAll();
			return;
		}
		state.windowAnimStartSec = state.displayWindowSec;
		state.windowAnimStartTime = 0;
		state.windowAnimating = true;
		requestAnimationFrame(animateWindow);
	}

	function setPaused(paused) {
		state.isPaused = paused;
		dom.btnLive.setAttribute("data-paused", paused ? "true" : "false");
		dom.btnLive.setAttribute("aria-pressed", paused ? "true" : "false");
		dom.btnLive.setAttribute(
			"title",
			paused ? "Retomar atualização ao vivo" : "Pausar atualização ao vivo",
		);
		dom.liveStatusText.textContent = paused ? "Pausado" : "Ao vivo";
		state.displayHistory = paused ? state.history.slice() : state.history;
		state.displayLive = state.live;
		state.displaySensors = state.sensors;
		state.displayDrives = state.drives;
		dom.liveActionIcon.innerHTML = paused
			? '<svg width="11" height="11" viewBox="0 0 12 12" fill="none"><path d="M3 2.2L9.8 6L3 9.8V2.2Z" fill="currentColor"/></svg>'
			: '<svg width="11" height="11" viewBox="0 0 12 12" fill="none"><rect x="2.5" y="2" width="2.3" height="8" rx="1" fill="currentColor"/><rect x="7.2" y="2" width="2.3" height="8" rx="1" fill="currentColor"/></svg>';
		if (!paused) renderNow();
		drawAll();
	}

	var colorSchemeQuery = window.matchMedia
		? window.matchMedia("(prefers-color-scheme: dark)")
		: null;
	function applyTheme(pref) {
		state.themePref = pref;
		var sysDark = colorSchemeQuery ? colorSchemeQuery.matches : true;
		state.resolvedTheme =
			pref === "system" ? (sysDark ? "dark" : "light") : pref;
		document.documentElement.setAttribute("data-theme", state.resolvedTheme);
		document.documentElement.setAttribute("data-theme-pref", pref);
		try {
			localStorage.setItem("hw_monitor_theme_pref", pref);
		} catch (_) {}
		dom.themeBtns.forEach(function (btn) {
			btn.setAttribute(
				"aria-checked",
				btn.getAttribute("data-theme-choice") === pref ? "true" : "false",
			);
		});
		drawAll();
	}

	function applyPayload(payload) {
		if (!payload || !payload.live) return;
		state.live = payload.live;
		state.sensors = Array.isArray(payload.sensors) ? payload.sensors : [];
		state.drives = Array.isArray(payload.drives) ? payload.drives : [];
		if (state.isPaused) return;
		state.displayLive = state.live;
		state.displaySensors = state.sensors;
		state.displayDrives = state.drives;
		if (document.hidden) return;
		renderNow();
		if (!state.windowAnimating) drawAll();
	}

	function connectStream() {
		var source = new EventSource("/api/stream");
		source.addEventListener("snapshot", function (evt) {
			setBanner("");
			var snap = JSON.parse(evt.data);
			state.history = Array.isArray(snap.history) ? snap.history : [];
			if (!state.isPaused) state.displayHistory = state.history;
			if (snap.latest) applyPayload(snap.latest);
			else drawAll();
		});
		source.addEventListener("sample", function (evt) {
			setBanner("");
			var sample = JSON.parse(evt.data);
			state.history.push(extractHistoryPoint(sample));
			if (state.history.length > MAX_HISTORY_SEC + 1) state.history.shift();
			applyPayload(sample);
		});
		source.addEventListener("error", function () {
			setBanner(
				"Sem conexão com o serviço local do Monitor de Hardware. Tentando reconectar...",
			);
		});
		window.addEventListener("beforeunload", function () {
			source.close();
		});
	}

	dom.btnLive.addEventListener("click", function () {
		setPaused(!state.isPaused);
	});
	dom.windowBtns.forEach(function (btn) {
		btn.addEventListener("click", function () {
			var sec = Number(btn.getAttribute("data-window"));
			if (Number.isFinite(sec) && sec > 0) setTimeWindow(sec);
		});
	});
	dom.themeBtns.forEach(function (btn) {
		btn.addEventListener("click", function () {
			var choice = btn.getAttribute("data-theme-choice");
			if (choice === "light" || choice === "dark" || choice === "system")
				applyTheme(choice);
		});
	});
	if (
		colorSchemeQuery &&
		typeof colorSchemeQuery.addEventListener === "function"
	) {
		colorSchemeQuery.addEventListener("change", function () {
			if (state.themePref === "system") applyTheme("system");
		});
	}
	if (typeof ResizeObserver === "function") {
		var ro = new ResizeObserver(drawAll);
		ro.observe(dom.cpuStage);
		ro.observe(dom.gpuStage);
	} else {
		window.addEventListener("resize", drawAll);
	}

	document.addEventListener("visibilitychange", function () {
		if (!document.hidden && !state.isPaused && state.displayLive) {
			renderNow();
			drawAll();
		}
	});
	charts.bindChartInteractions("cpu", dom, state, drawOne);
	charts.bindChartInteractions("gpu", dom, state, drawOne);
	applyTheme(state.themePref);
	connectStream();
})();
