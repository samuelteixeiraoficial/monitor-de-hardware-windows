(function (global) {
	"use strict";

	var fmt = global.HardwareMonitorFormat;
	var isFiniteNum = fmt.isFiniteNum;
	var clamp = fmt.clamp;

	function findSensorDef(defs, id) {
		for (var i = 0; i < defs.length; i++) {
			if (defs[i].id === id) return defs[i];
		}
		return null;
	}

	function createSensorRow(def) {
		var row = document.createElement("div");
		row.className = "sensor-row";
		row.setAttribute("role", "listitem");
		row.setAttribute("data-tone", "na");

		var nameEl = document.createElement("span");
		nameEl.className = "sensor-name";
		nameEl.textContent = def.name;

		var trackEl = document.createElement("div");
		trackEl.className = "sensor-bar-track";
		trackEl.setAttribute("aria-hidden", "true");
		var fillEl = document.createElement("div");
		fillEl.className = "sensor-bar-fill";
		fillEl.setAttribute("data-tone", "na");
		trackEl.appendChild(fillEl);

		var badgeCell = document.createElement("div");
		badgeCell.className = "sensor-badge-cell";
		var pillEl = document.createElement("span");
		pillEl.className = "status-pill sensor-pill";
		pillEl.setAttribute("data-tone", "na");
		badgeCell.appendChild(pillEl);

		var tempEl = document.createElement("span");
		tempEl.className = "sensor-temp";

		row.appendChild(nameEl);
		row.appendChild(trackEl);
		row.appendChild(badgeCell);
		row.appendChild(tempEl);
		return {
			row: row,
			refs: { row: row, fill: fillEl, pill: pillEl, temp: tempEl },
		};
	}

	function createDriveRow(drive) {
		var item = document.createElement("div");
		item.className = "drive-item";
		item.setAttribute("role", "listitem");

		var topRow = document.createElement("div");
		topRow.className = "drive-top-row";
		var nameGroup = document.createElement("div");
		nameGroup.className = "drive-name-group";
		var nameEl = document.createElement("span");
		nameEl.className = "drive-name";
		nameEl.textContent = drive.name;
		var roleEl = document.createElement("span");
		roleEl.className = "drive-role";
		roleEl.textContent = drive.role;
		nameGroup.appendChild(nameEl);
		nameGroup.appendChild(roleEl);
		var tempBadge = document.createElement("span");
		tempBadge.className = "drive-temp-badge";
		topRow.appendChild(nameGroup);
		topRow.appendChild(tempBadge);

		var trackEl = document.createElement("div");
		trackEl.className = "drive-bar-track";
		trackEl.setAttribute("role", "progressbar");
		trackEl.setAttribute("aria-label", "Espaço ocupado em " + drive.name);
		trackEl.setAttribute("aria-valuemin", "0");
		trackEl.setAttribute("aria-valuemax", "100");
		trackEl.setAttribute("aria-valuenow", "0");
		var fillEl = document.createElement("div");
		fillEl.className = "drive-bar-fill";
		fillEl.setAttribute("data-near-capacity", "false");
		trackEl.appendChild(fillEl);

		var bottomRow = document.createElement("div");
		bottomRow.className = "drive-bottom-row";
		var usedEl = document.createElement("span");
		usedEl.className = "drive-used-text";
		var freeEl = document.createElement("span");
		freeEl.className = "drive-free-text";
		bottomRow.appendChild(usedEl);
		bottomRow.appendChild(freeEl);

		item.appendChild(topRow);
		item.appendChild(trackEl);
		item.appendChild(bottomRow);
		return {
			item: item,
			refs: {
				tempBadge: tempBadge,
				track: trackEl,
				fill: fillEl,
				usedText: usedEl,
				freeText: freeEl,
			},
		};
	}

	function reconcileRows(dom, state, sensors, drives, registries) {
		var sSig = sensors
			.map(function (d) {
				return d.id + ":" + d.name;
			})
			.join("|");
		if (sSig !== state.sensorSignature) {
			state.sensorSignature = sSig;
			registries.sensors = {};
			dom.sensorsList.textContent = "";
			dom.sensorsCountLabel.textContent =
				sensors.length === 0
					? ""
					: sensors.length + (sensors.length === 1 ? " sensor" : " sensores");
			sensors.forEach(function (def) {
				var built = createSensorRow(def);
				dom.sensorsList.appendChild(built.row);
				registries.sensors[def.id] = built.refs;
			});
		}

		var dSig = drives
			.map(function (d) {
				return d.id + ":" + d.name + ":" + d.role;
			})
			.join("|");
		if (dSig !== state.driveSignature) {
			state.driveSignature = dSig;
			registries.drives = {};
			dom.drivesList.textContent = "";
			dom.drivesCountLabel.textContent =
				drives.length === 0
					? ""
					: drives.length + (drives.length === 1 ? " unidade" : " unidades");
			drives.forEach(function (drive) {
				var built = createDriveRow(drive);
				dom.drivesList.appendChild(built.item);
				registries.drives[drive.id] = built.refs;
			});
		}
	}

	function updateRamScaleLabels(dom, state, ramTotal) {
		if (!dom.ramScaleLabels || !isFiniteNum(ramTotal) || ramTotal <= 0) return;
		var rounded = Math.round(ramTotal);
		var key = String(rounded);
		if (key === state.lastRamScaleKey) return;
		state.lastRamScaleKey = key;
		dom.ramScaleLabels.textContent = "";
		for (var i = 0; i <= 4; i++) {
			var span = document.createElement("span");
			span.textContent = Math.round((rounded * i) / 4) + " GB";
			dom.ramScaleLabels.appendChild(span);
		}
	}

	function renderCpuCard(dom, live, temps, cpuDef) {
		var cpuPct = isFiniteNum(live.cpu) ? Math.round(live.cpu) : null;
		var load = fmt.classifyLoad(live.cpu);
		var therm = fmt.classifyThermal(temps.cpu, cpuDef);
		dom.cpuUsageVal.textContent = cpuPct !== null ? String(cpuPct) : "—";
		dom.cpuLoadPill.textContent = load.label;
		dom.cpuLoadPill.setAttribute("data-tone", load.tone);
		dom.cpuTempVal.textContent = therm.text;
		dom.cpuTempDot.setAttribute("data-tone", therm.tone);
		dom.cpuStage.setAttribute(
			"aria-label",
			cpuPct !== null
				? "Gráfico do processador: uso atual " +
						cpuPct +
						"%, temperatura " +
						therm.text
				: "Gráfico do processador: aguardando leitura",
		);
	}

	function renderGpuCard(dom, live, temps, gpuDef) {
		var gpuPct = isFiniteNum(live.gpu) ? Math.round(live.gpu) : null;
		var load = fmt.classifyLoad(live.gpu);
		var therm = fmt.classifyThermal(temps.gpu, gpuDef);
		var watts = isFiniteNum(live.gpu_power) ? Math.round(live.gpu_power) : null;
		dom.gpuUsageVal.textContent = gpuPct !== null ? String(gpuPct) : "—";
		dom.gpuLoadPill.textContent = load.label;
		dom.gpuLoadPill.setAttribute("data-tone", load.tone);
		dom.gpuPowerVal.textContent = watts !== null ? watts + " W" : "—";
		dom.gpuTempVal.textContent = therm.text;
		dom.gpuTempDot.setAttribute("data-tone", therm.tone);

		var hasVram =
			isFiniteNum(live.vram_used_gb) &&
			isFiniteNum(live.vram_total_gb) &&
			live.vram_total_gb > 0;
		if (!hasVram) {
			dom.vramUsedText.textContent = "Indisponível";
			dom.vramFreeText.textContent = "";
			dom.vramMeterFill.style.width = "0%";
			dom.vramMeterFill.setAttribute("data-near-limit", "false");
			dom.vramProgressbar.setAttribute("aria-valuenow", "0");
			return;
		}
		var total = live.vram_total_gb;
		var used = Math.round(live.vram_used_gb * 10) / 10;
		var free = Math.max(0, Math.round((total - used) * 10) / 10);
		var pct = clamp((used / total) * 100, 0, 100);
		dom.vramUsedText.textContent =
			fmt.formatPtDecimal(used, 1) + " GB de " + fmt.formatMemoryGb(total);
		dom.vramFreeText.textContent =
			"(" + fmt.formatPtDecimal(free, 1) + " GB livres)";
		dom.vramMeterFill.style.width = pct.toFixed(1) + "%";
		dom.vramMeterFill.setAttribute(
			"data-near-limit",
			pct >= 85 ? "true" : "false",
		);
		dom.vramProgressbar.setAttribute(
			"aria-valuemax",
			String(Math.round(total * 10) / 10),
		);
		dom.vramProgressbar.setAttribute("aria-valuenow", String(used));
	}

	function renderRamCard(dom, state, live) {
		var hasRam =
			isFiniteNum(live.ram_used_gb) &&
			isFiniteNum(live.ram_total_gb) &&
			live.ram_total_gb > 0;
		if (!hasRam) {
			dom.ramPercentPill.textContent = "—";
			dom.ramPercentPill.setAttribute("data-tone", "na");
			dom.ramUsedPrimary.textContent = "—";
			dom.ramTotalSecondary.textContent = "";
			dom.ramFreeCallout.textContent = "Indisponível";
			dom.ramMeterFill.style.width = "0%";
			dom.ramTileUsed.textContent = "—";
			dom.ramTileUsedPct.textContent = "—";
			dom.ramTileFree.textContent = "—";
			dom.ramTileFreePct.textContent = "—";
			return;
		}
		var total = live.ram_total_gb;
		var used = Math.round(live.ram_used_gb * 10) / 10;
		var free = Math.max(0, Math.round((total - used) * 10) / 10);
		var pctInt = clamp(Math.round((used / total) * 100), 0, 100);
		var tone = pctInt >= 88 ? "hot" : pctInt >= 75 ? "warm" : "normal";
		dom.ramPercentPill.textContent = pctInt + "%";
		dom.ramPercentPill.setAttribute("data-tone", tone);
		dom.ramUsedPrimary.textContent = fmt.formatPtDecimal(used, 1) + " GB";
		dom.ramTotalSecondary.textContent = "de " + fmt.formatMemoryGb(total);
		dom.ramFreeCallout.textContent =
			fmt.formatPtDecimal(free, 1) + " GB livres";
		dom.ramMeterFill.style.width =
			clamp((used / total) * 100, 0, 100).toFixed(1) + "%";
		dom.ramMeterFill.setAttribute(
			"data-near-limit",
			pctInt >= 80 ? "true" : "false",
		);
		dom.ramProgressbar.setAttribute(
			"aria-valuemax",
			String(Math.round(total * 10) / 10),
		);
		dom.ramProgressbar.setAttribute("aria-valuenow", String(used));
		updateRamScaleLabels(dom, state, total);
		dom.ramTileUsed.textContent = fmt.formatPtDecimal(used, 1) + " GB";
		dom.ramTileUsedPct.textContent = pctInt + "% ocupados";
		dom.ramTileFree.textContent = fmt.formatPtDecimal(free, 1) + " GB";
		dom.ramTileFreePct.textContent = 100 - pctInt + "% livres";
	}

	function updateOneDriveRow(refs, drive, sensors, temps) {
		var totalGb = isFiniteNum(drive.total_gb) ? drive.total_gb : 0;
		var usedGb = isFiniteNum(drive.used_gb) ? drive.used_gb : 0;
		var pct =
			totalGb > 0 ? clamp(Math.round((usedGb / totalGb) * 100), 0, 100) : 0;
		var nearCap = pct >= 85;
		var freeGb = Math.max(0, totalGb - usedGb);
		refs.track.setAttribute("aria-valuenow", String(pct));
		refs.fill.setAttribute("data-near-capacity", nearCap ? "true" : "false");
		refs.fill.style.width = pct + "%";
		refs.usedText.textContent =
			fmt.formatCapacity(usedGb) +
			" de " +
			fmt.formatCapacity(totalGb) +
			" (" +
			pct +
			"%)";
		refs.freeText.setAttribute(
			"data-near-capacity",
			nearCap ? "true" : "false",
		);
		refs.freeText.textContent = fmt.formatCapacity(freeGb) + " livres";

		var sDef = drive.sensor_id ? findSensorDef(sensors, drive.sensor_id) : null;
		var rawTemp = sDef && sDef.available ? temps[drive.sensor_id] : null;
		if (isFiniteNum(rawTemp)) {
			refs.tempBadge.setAttribute("data-available", "true");
			refs.tempBadge.textContent = Math.round(rawTemp) + " °C";
			refs.tempBadge.removeAttribute("title");
			return;
		}
		refs.tempBadge.setAttribute("data-available", "false");
		refs.tempBadge.textContent = "Indisponível";
		refs.tempBadge.setAttribute(
			"title",
			"Leitura de temperatura indisponível para esta unidade",
		);
	}

	function renderReadouts(dom, state, registries) {
		var live = state.displayLive || state.live;
		var sensors = state.displaySensors;
		var drives = state.displayDrives;
		var temps = live && live.temps ? live.temps : {};

		reconcileRows(dom, state, sensors, drives, registries);
		renderCpuCard(dom, live, temps, findSensorDef(sensors, "cpu"));
		renderGpuCard(dom, live, temps, findSensorDef(sensors, "gpu"));
		renderRamCard(dom, state, live);

		sensors.forEach(function (def) {
			var refs = registries.sensors[def.id];
			if (!refs) return;
			var info = fmt.classifyThermal(def.available ? temps[def.id] : null, def);
			refs.row.setAttribute("data-tone", info.tone);
			refs.fill.setAttribute("data-tone", info.tone);
			refs.fill.style.width = info.pct.toFixed(1) + "%";
			refs.pill.setAttribute("data-tone", info.tone);
			refs.pill.textContent = info.label;
			refs.temp.textContent = info.text;
		});

		drives.forEach(function (drive) {
			var refs = registries.drives[drive.id];
			if (refs) updateOneDriveRow(refs, drive, sensors, temps);
		});
	}

	global.HardwareMonitorRows = { renderReadouts: renderReadouts };
})(window);
