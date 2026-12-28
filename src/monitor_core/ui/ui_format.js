(function (global) {
	"use strict";

	function isFiniteNum(v) {
		return typeof v === "number" && Number.isFinite(v);
	}

	function clamp(val, min, max) {
		return Math.max(min, Math.min(max, val));
	}

	function formatPtDecimal(num, digits) {
		return num.toFixed(digits).replace(".", ",");
	}

	function formatCapacity(gb) {
		if (!isFiniteNum(gb)) return "—";
		if (gb >= 1000) {
			var tb = gb / 1000;
			var decimals = Math.round(tb * 100) % 100 === 0 ? 0 : 2;
			return formatPtDecimal(tb, decimals) + " TB";
		}
		return Math.round(gb) + " GB";
	}

	function formatMemoryGb(gb) {
		if (!isFiniteNum(gb)) return "—";
		var digits = Math.abs(gb - Math.round(gb)) < 0.05 ? 0 : 1;
		return formatPtDecimal(gb, digits) + " GB";
	}

	function formatTimeOffsetPt(secAgo) {
		var s = Math.max(0, Math.round(secAgo));
		if (s === 0) return "Agora";
		if (s < 60) return "Há " + s + " s";
		var mins = Math.floor(s / 60);
		var rem = s % 60;
		if (rem === 0) return "Há " + mins + " min";
		var remStr = rem < 10 ? "0" + rem : String(rem);
		return "Há " + mins + " min " + remStr + " s";
	}

	function classifyLoad(pct) {
		if (!isFiniteNum(pct)) return { label: "Indisponível", tone: "na" };
		var rounded = Math.round(pct);
		if (rounded >= 73) return { label: "Intenso", tone: "hot" };
		if (rounded >= 40) return { label: "Moderado", tone: "warm" };
		return { label: "Leve", tone: "normal" };
	}

	function classifyThermal(temp, def) {
		if (!def || !def.available || !isFiniteNum(temp)) {
			return { label: "Indisponível", tone: "na", text: "—", pct: 0 };
		}
		var rounded = Math.round(temp);
		var tone = "normal";
		var label = "Normal";
		if (rounded >= def.hot_at) {
			tone = "hot";
			label = "Quente";
		} else if (rounded >= def.warm_at) {
			tone = "warm";
			label = "Aquecendo";
		}
		var span = Math.max(1, def.max_scale - def.min_scale);
		var pct = clamp(((temp - def.min_scale) / span) * 100, 6, 100);
		return { label: label, tone: tone, text: rounded + " °C", pct: pct };
	}

	var PALETTES = {
		dark: {
			cpu: {
				stroke: "#60A5FA",
				fillTop: "rgba(96, 165, 250, 0.25)",
				fillBottom: "rgba(96, 165, 250, 0.0)",
				halo: "rgba(96, 165, 250, 0.28)",
				grid: "rgba(255, 255, 255, 0.065)",
				hairline: "rgba(255, 255, 255, 0.34)",
				axisText: "#8792A3",
				pointCenter: "#161920",
			},
			gpu: {
				stroke: "#818CF8",
				fillTop: "rgba(129, 140, 248, 0.25)",
				fillBottom: "rgba(129, 140, 248, 0.0)",
				halo: "rgba(129, 140, 248, 0.28)",
				grid: "rgba(255, 255, 255, 0.065)",
				hairline: "rgba(255, 255, 255, 0.34)",
				axisText: "#8792A3",
				pointCenter: "#161920",
			},
		},
		light: {
			cpu: {
				stroke: "#2563EB",
				fillTop: "rgba(37, 99, 235, 0.20)",
				fillBottom: "rgba(37, 99, 235, 0.0)",
				halo: "rgba(37, 99, 235, 0.22)",
				grid: "rgba(15, 23, 42, 0.065)",
				hairline: "rgba(15, 23, 42, 0.28)",
				axisText: "#64748B",
				pointCenter: "#FFFFFF",
			},
			gpu: {
				stroke: "#6366F1",
				fillTop: "rgba(99, 102, 241, 0.20)",
				fillBottom: "rgba(99, 102, 241, 0.0)",
				halo: "rgba(99, 102, 241, 0.22)",
				grid: "rgba(15, 23, 42, 0.065)",
				hairline: "rgba(15, 23, 42, 0.28)",
				axisText: "#64748B",
				pointCenter: "#FFFFFF",
			},
		},
	};

	function getChartPalette(kind, resolvedTheme) {
		var mode = resolvedTheme === "dark" ? PALETTES.dark : PALETTES.light;
		return kind === "cpu" ? mode.cpu : mode.gpu;
	}

	global.HardwareMonitorFormat = {
		isFiniteNum: isFiniteNum,
		clamp: clamp,
		formatPtDecimal: formatPtDecimal,
		formatCapacity: formatCapacity,
		formatMemoryGb: formatMemoryGb,
		formatTimeOffsetPt: formatTimeOffsetPt,
		classifyLoad: classifyLoad,
		classifyThermal: classifyThermal,
		getChartPalette: getChartPalette,
	};
})(window);
