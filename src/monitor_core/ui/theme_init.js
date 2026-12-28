(function () {
	try {
		var saved = null;
		try {
			saved = localStorage.getItem("hw_monitor_theme_pref");
		} catch (_) {}
		var pref =
			saved === "light" || saved === "dark" || saved === "system"
				? saved
				: "system";
		var sysDark =
			window.matchMedia &&
			window.matchMedia("(prefers-color-scheme: dark)").matches;
		var resolved = pref === "system" ? (sysDark ? "dark" : "light") : pref;
		document.documentElement.setAttribute("data-theme", resolved);
		document.documentElement.setAttribute("data-theme-pref", pref);
	} catch (_) {}
})();
