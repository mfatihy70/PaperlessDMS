// One log line per request: method, ROUTE TEMPLATE (not the raw URL, so no search words),
// status, duration in ms, cancelled yes/no, TraceIdentifier.
// Level: 5xx Error; 4xx except 404 Warning; else Information; client cancel Information.
// Unhandled exception: log only its TYPE, then rethrow.
