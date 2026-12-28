(function (global) {
	"use strict";

	var fmt = global.HardwareMonitorFormat;
	var math = global.HardwareMonitorChartMath;
	var clamp = fmt.clamp;
	var isFiniteNum = fmt.isFiniteNum;

	function drawGrid(ctx, plot, palette) {
		ctx.font = "500 11px Inter, system-ui, -apple-system, sans-serif";
		ctx.textBaseline = "middle";
		ctx.textAlign = "right";
		var yLevels = [0, 25, 50, 75, 100];
		for (var g = 0; g < yLevels.length; g++) {
			var pct = yLevels[g];
			var y = plot.top + plot.height * (1 - pct / 100);
			var crispY = Math.round(y) + 0.5;
			ctx.beginPath();
			ctx.strokeStyle = palette.grid;
			ctx.lineWidth = 1;
			ctx.moveTo(plot.left, crispY);
			ctx.lineTo(plot.right, crispY);
			ctx.stroke();
			ctx.fillStyle = palette.axisText;
			ctx.fillText(pct + "%", plot.left - 7, y);
		}
	}

	function tickAlignment(idx, total) {
		if (idx === 0) return "left";
		if (idx === total - 1) return "right";
		return "center";
	}

	function drawTimeAxis(
		ctx,
		plot,
		cssW,
		cssH,
		winSec,
		targetWindowSec,
		palette,
	) {
		var ticks = math.buildTimeTicks(winSec, targetWindowSec);
		ctx.textBaseline = "bottom";
		var minSpacing = cssW < 420 ? 58 : 48;
		var lastX = -999;
		for (var i = 0; i < ticks.length; i++) {
			var tk = ticks[i];
			var tx = plot.left + plot.width * (1 - tk.sec / winSec);
			if (tx < plot.left - 2 || tx > plot.right + 2) continue;
			var isEdge = i === 0 || i === ticks.length - 1;
			if (i !== ticks.length - 1 && tx - lastX < minSpacing) continue;
			if (!isEdge && plot.right - tx < minSpacing) continue;
			ctx.textAlign = tickAlignment(i, ticks.length);
			ctx.fillStyle = palette.axisText;
			ctx.fillText(tk.label, tx, cssH - 2);
			lastX = tx;
		}
	}

	function drawSegments(ctx, segments, plot, palette) {
		ctx.save();
		ctx.beginPath();
		ctx.rect(plot.left, plot.top - 2, plot.width, plot.height + 4);
		ctx.clip();

		var grad = ctx.createLinearGradient(0, plot.top, 0, plot.bottom);
		grad.addColorStop(0, palette.fillTop);
		grad.addColorStop(1, palette.fillBottom);

		for (var i = 0; i < segments.length; i++) {
			var seg = segments[i];
			if (seg.xs.length < 2) continue;
			ctx.beginPath();
			math.traceMonotoneSpline(ctx, seg.xs, seg.ys);
			ctx.lineTo(seg.xs[seg.xs.length - 1], plot.bottom);
			ctx.lineTo(seg.xs[0], plot.bottom);
			ctx.closePath();
			ctx.fillStyle = grad;
			ctx.fill();

			ctx.beginPath();
			math.traceMonotoneSpline(ctx, seg.xs, seg.ys);
			ctx.strokeStyle = palette.stroke;
			ctx.lineWidth = 2.1;
			ctx.lineJoin = "round";
			ctx.lineCap = "round";
			ctx.stroke();
		}
		ctx.restore();
	}

	function findNearestPoint(points, targetAge) {
		var best = points[0];
		var bestDist = Math.abs(best.ageSec - targetAge);
		for (var i = 1; i < points.length; i++) {
			var d = Math.abs(points[i].ageSec - targetAge);
			if (d < bestDist) {
				bestDist = d;
				best = points[i];
			}
		}
		return best;
	}

	function hideTooltip(tooltip) {
		tooltip.setAttribute("data-visible", "false");
		tooltip.style.transform = "";
	}

	function drawDot(ctx, x, y, radius, color) {
		ctx.beginPath();
		ctx.arc(x, y, radius, 0, Math.PI * 2);
		ctx.fillStyle = color;
		ctx.fill();
	}

	function drawHoverOverlay(
		ctx,
		plot,
		cssW,
		palette,
		cfg,
		hoverState,
		points,
		winSec,
	) {
		if (!hoverState.active) {
			var lastPt = points[points.length - 1];
			drawDot(ctx, lastPt.x, lastPt.y, 5.5, palette.halo);
			drawDot(ctx, lastPt.x, lastPt.y, 2.8, palette.stroke);
			hideTooltip(cfg.tooltip);
			return;
		}
		var targetAge =
			hoverState.keyOffsetSec !== null
				? clamp(hoverState.keyOffsetSec, 0, winSec)
				: clamp((1 - clamp(hoverState.ratioX, 0, 1)) * winSec, 0, winSec);
		var best = findNearestPoint(points, targetAge);

		var crispHx = Math.round(best.x) + 0.5;
		ctx.beginPath();
		ctx.strokeStyle = palette.hairline;
		ctx.lineWidth = 1;
		ctx.setLineDash([3, 3]);
		ctx.moveTo(crispHx, plot.top);
		ctx.lineTo(crispHx, plot.bottom);
		ctx.stroke();
		ctx.setLineDash([]);

		drawDot(ctx, best.x, best.y, 7.5, palette.halo);
		drawDot(ctx, best.x, best.y, 4.2, palette.stroke);
		drawDot(ctx, best.x, best.y, 1.9, palette.pointCenter);

		cfg.ttTime.textContent = fmt.formatTimeOffsetPt(best.ageSec);
		cfg.ttUsage.textContent = Math.round(best.val) + "%";
		cfg.ttTemp.textContent = isFiniteNum(best.temp)
			? Math.round(best.temp) + " °C"
			: "—";
		cfg.tooltip.setAttribute("data-visible", "true");

		var ttW = cfg.tooltip.offsetWidth || 144;
		var ttH = cfg.tooltip.offsetHeight || 74;
		var txPos = best.x + 14;
		if (txPos + ttW > cssW - 6) txPos = best.x - ttW - 14;
		txPos = clamp(txPos, 6, Math.max(6, cssW - ttW - 6));
		var tyPos = clamp(
			best.y - ttH * 0.5,
			6,
			Math.max(6, plot.bottom - ttH - 2),
		);
		cfg.tooltip.style.transform =
			"translate3d(" +
			Math.round(txPos) +
			"px, " +
			Math.round(tyPos) +
			"px, 0)";
	}

	function chartConfig(kind, dom) {
		if (kind === "cpu") {
			return {
				canvas: dom.cpuCanvas,
				stage: dom.cpuStage,
				tooltip: dom.cpuTooltip,
				ttTime: dom.cpuTtTime,
				ttUsage: dom.cpuTtUsage,
				ttTemp: dom.cpuTtTemp,
				metricKey: "cpu",
				tempKey: "cpu_temp",
			};
		}
		return {
			canvas: dom.gpuCanvas,
			stage: dom.gpuStage,
			tooltip: dom.gpuTooltip,
			ttTime: dom.gpuTtTime,
			ttUsage: dom.gpuTtUsage,
			ttTemp: dom.gpuTtTemp,
			metricKey: "gpu",
			tempKey: "gpu_temp",
		};
	}

	function drawChart(kind, dom, state, maxHistorySec) {
		var cfg = chartConfig(kind, dom);
		var rect = cfg.stage.getBoundingClientRect();
		var cssW = Math.max(120, Math.floor(rect.width));
		var cssH = Math.max(120, Math.floor(rect.height));
		var dpr = Math.min(window.devicePixelRatio || 1, 2);
		var pxW = Math.round(cssW * dpr);
		var pxH = Math.round(cssH * dpr);
		if (cfg.canvas.width !== pxW || cfg.canvas.height !== pxH) {
			cfg.canvas.width = pxW;
			cfg.canvas.height = pxH;
		}
		var ctx = cfg.canvas.getContext("2d");
		if (!ctx) return;

		ctx.save();
		ctx.scale(dpr, dpr);
		ctx.clearRect(0, 0, cssW, cssH);

		var palette = fmt.getChartPalette(kind, state.resolvedTheme);
		var plot = math.getPlotGeometry(cssW, cssH);
		var winSec = clamp(state.displayWindowSec, 10, maxHistorySec);
		drawGrid(ctx, plot, palette);
		drawTimeAxis(ctx, plot, cssW, cssH, winSec, state.targetWindowSec, palette);

		var hist = state.isPaused ? state.displayHistory : state.history;
		if (hist.length === 0) {
			hideTooltip(cfg.tooltip);
			ctx.restore();
			return;
		}
		var series = math.collectChartSegments(
			hist,
			cfg.metricKey,
			cfg.tempKey,
			plot,
			winSec,
		);
		if (series.visiblePoints.length === 0) {
			hideTooltip(cfg.tooltip);
			ctx.restore();
			return;
		}
		drawSegments(ctx, series.segments, plot, palette);
		drawHoverOverlay(
			ctx,
			plot,
			cssW,
			palette,
			cfg,
			state.hover[kind],
			series.visiblePoints,
			winSec,
		);
		ctx.restore();
	}

	function stepKeyOffset(hoverState, delta, maxWin) {
		var current =
			hoverState.active && hoverState.keyOffsetSec !== null
				? hoverState.keyOffsetSec
				: 0;
		hoverState.active = true;
		hoverState.keyOffsetSec = clamp(current + delta, 0, maxWin);
	}

	function handleChartKeydown(event, hoverState, targetWindowSec, redraw) {
		var step = targetWindowSec <= 60 ? 2 : targetWindowSec <= 300 ? 10 : 30;
		if (event.key === "ArrowLeft") {
			event.preventDefault();
			stepKeyOffset(hoverState, step, targetWindowSec);
			redraw();
		} else if (event.key === "ArrowRight") {
			event.preventDefault();
			stepKeyOffset(hoverState, -step, targetWindowSec);
			redraw();
		} else if (event.key === "Escape" && hoverState.active) {
			event.preventDefault();
			hoverState.active = false;
			hoverState.keyOffsetSec = null;
			redraw();
		}
	}

	function bindChartInteractions(kind, dom, state, redrawFn) {
		var stage = kind === "cpu" ? dom.cpuStage : dom.gpuStage;
		var hoverState = state.hover[kind];
		var redraw = function () {
			redrawFn(kind);
		};

		function updatePointer(clientX) {
			var rect = stage.getBoundingClientRect();
			var plot = math.getPlotGeometry(rect.width, rect.height);
			hoverState.active = true;
			hoverState.keyOffsetSec = null;
			hoverState.ratioX =
				clamp(clientX - rect.left - plot.left, 0, plot.width) / plot.width;
			redraw();
		}

		stage.addEventListener("pointermove", function (e) {
			updatePointer(e.clientX);
		});
		stage.addEventListener("pointerdown", function (e) {
			if (e.pointerType === "touch") updatePointer(e.clientX);
		});
		stage.addEventListener("pointerleave", function () {
			hoverState.active = false;
			hoverState.keyOffsetSec = null;
			redraw();
		});
		stage.addEventListener("keydown", function (e) {
			handleChartKeydown(e, hoverState, state.targetWindowSec, redraw);
		});
		stage.addEventListener("blur", function () {
			hoverState.active = false;
			hoverState.keyOffsetSec = null;
			redraw();
		});
	}

	global.HardwareMonitorCharts = {
		drawChart: drawChart,
		bindChartInteractions: bindChartInteractions,
	};
})(window);
