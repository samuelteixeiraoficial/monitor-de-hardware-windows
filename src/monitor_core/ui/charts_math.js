(function (global) {
	"use strict";

	var fmt = global.HardwareMonitorFormat;
	var isFiniteNum = fmt.isFiniteNum;
	var clamp = fmt.clamp;

	var FIXED_TICKS = {
		60: [
			{ sec: 60, label: "-1 min" },
			{ sec: 45, label: "-45 s" },
			{ sec: 30, label: "-30 s" },
			{ sec: 15, label: "-15 s" },
			{ sec: 0, label: "Agora" },
		],
		300: [
			{ sec: 300, label: "-5 min" },
			{ sec: 240, label: "-4 min" },
			{ sec: 180, label: "-3 min" },
			{ sec: 120, label: "-2 min" },
			{ sec: 60, label: "-1 min" },
			{ sec: 0, label: "Agora" },
		],
		900: [
			{ sec: 900, label: "-15 min" },
			{ sec: 720, label: "-12 min" },
			{ sec: 540, label: "-9 min" },
			{ sec: 360, label: "-6 min" },
			{ sec: 180, label: "-3 min" },
			{ sec: 0, label: "Agora" },
		],
	};

	function buildTimeTicks(windowSec, targetWindowSec) {
		if (
			Math.abs(windowSec - targetWindowSec) < 1 &&
			FIXED_TICKS[targetWindowSec]
		) {
			return FIXED_TICKS[targetWindowSec];
		}
		var list = [];
		for (var i = 4; i >= 1; i--) {
			var s = Math.round((windowSec * i) / 4);
			var lbl = s >= 60 ? "-" + Math.round(s / 60) + " min" : "-" + s + " s";
			list.push({ sec: s, label: lbl });
		}
		list.push({ sec: 0, label: "Agora" });
		return list;
	}

	function computeSlopes(xs, ys) {
		var n = xs.length;
		var dxs = new Array(n - 1);
		var ms = new Array(n - 1);
		for (var i = 0; i < n - 1; i++) {
			var dx = xs[i + 1] - xs[i];
			dxs[i] = dx;
			ms[i] = dx > 1e-5 ? (ys[i + 1] - ys[i]) / dx : 0;
		}
		return { dxs: dxs, ms: ms };
	}

	function limitTangents(tangents, ms) {
		for (var k = 0; k < ms.length; k++) {
			if (ms[k] === 0) {
				tangents[k] = 0;
				tangents[k + 1] = 0;
				continue;
			}
			var a = tangents[k] / ms[k];
			var b = tangents[k + 1] / ms[k];
			var sq = a * a + b * b;
			if (sq > 9) {
				var tau = 3 / Math.sqrt(sq);
				tangents[k] = tau * a * ms[k];
				tangents[k + 1] = tau * b * ms[k];
			}
		}
	}

	function traceMonotoneSpline(ctx, xs, ys) {
		var n = xs.length;
		if (n === 0) return;
		ctx.moveTo(xs[0], ys[0]);
		if (n === 1) return;
		if (n === 2) {
			ctx.lineTo(xs[1], ys[1]);
			return;
		}
		var slopes = computeSlopes(xs, ys);
		var tangents = new Array(n);
		tangents[0] = slopes.ms[0];
		tangents[n - 1] = slopes.ms[n - 2];
		for (var j = 1; j < n - 1; j++) {
			var sameSign = slopes.ms[j - 1] * slopes.ms[j] > 0;
			tangents[j] = sameSign ? (slopes.ms[j - 1] + slopes.ms[j]) * 0.5 : 0;
		}
		limitTangents(tangents, slopes.ms);
		for (var s = 0; s < n - 1; s++) {
			var segDx = slopes.dxs[s];
			if (segDx < 1.25) {
				ctx.lineTo(xs[s + 1], ys[s + 1]);
				continue;
			}
			var third = segDx / 3;
			ctx.bezierCurveTo(
				xs[s] + third,
				ys[s] + tangents[s] * third,
				xs[s + 1] - third,
				ys[s + 1] - tangents[s + 1] * third,
				xs[s + 1],
				ys[s + 1],
			);
		}
	}

	function getPlotGeometry(width, height) {
		var padLeft = 36;
		var padRight = 10;
		var padTop = 10;
		var padBottom = 24;
		return {
			left: padLeft,
			right: Math.max(padLeft + 40, width - padRight),
			top: padTop,
			bottom: Math.max(padTop + 40, height - padBottom),
			width: Math.max(40, width - padLeft - padRight),
			height: Math.max(40, height - padTop - padBottom),
		};
	}

	function sampleAgeSeconds(sample, index, total, newestTs) {
		if (isFiniteNum(sample.ts) && isFiniteNum(newestTs)) {
			return Math.max(0, newestTs - sample.ts);
		}
		return total - 1 - index;
	}

	function appendSegmentPoint(state, point) {
		var cur = state.curSeg;
		var hasGap = cur && cur.ages[cur.ages.length - 1] - point.ageSec > 5.0;
		if (!cur || hasGap) {
			if (cur) state.segments.push(cur);
			cur = { xs: [], ys: [], ages: [] };
			state.curSeg = cur;
		}
		cur.xs.push(point.x);
		cur.ys.push(point.y);
		cur.ages.push(point.ageSec);
		state.visiblePoints.push(point);
	}

	function collectChartSegments(hist, metricKey, tempKey, plot, winSec) {
		var state = { segments: [], visiblePoints: [], curSeg: null };
		var newestTs = hist[hist.length - 1].ts;

		for (var i = 0; i < hist.length; i++) {
			var sample = hist[i];
			var ageSec = sampleAgeSeconds(sample, i, hist.length, newestTs);
			if (ageSec > winSec + 1) continue;
			var rawVal = sample[metricKey];
			if (!isFiniteNum(rawVal)) {
				if (state.curSeg) state.segments.push(state.curSeg);
				state.curSeg = null;
				continue;
			}
			var val = clamp(rawVal, 0, 100);
			appendSegmentPoint(state, {
				ageSec: ageSec,
				x: plot.left + plot.width * (1 - clamp(ageSec, 0, winSec) / winSec),
				y: plot.top + plot.height * (1 - val / 100),
				val: val,
				temp: sample[tempKey],
			});
		}
		if (state.curSeg) state.segments.push(state.curSeg);
		return { segments: state.segments, visiblePoints: state.visiblePoints };
	}

	global.HardwareMonitorChartMath = {
		buildTimeTicks: buildTimeTicks,
		traceMonotoneSpline: traceMonotoneSpline,
		getPlotGeometry: getPlotGeometry,
		collectChartSegments: collectChartSegments,
	};
})(window);
