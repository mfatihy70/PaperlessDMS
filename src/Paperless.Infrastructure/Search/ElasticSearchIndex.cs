// ISearchIndex with a typed HttpClient (no extra package). SearchOptions record at the top:
//   Endpoint, IndexName ("paperless-documents-v1"), ApiKey?, TimeoutSeconds (10)
//
// EnsureIndex: create if missing (1 shard, 0 replicas, dynamic "strict"; tolerate
//   "resource_already_exists"): documentId integer, jobId keyword, title text, fileName text,
//   text text with index_options "offsets". Call it before every read/write.
// Write: PUT _doc/{id}?version={revision}&version_type=external_gte&refresh=wait_for
//   HTTP 409 = a newer version is already there -> treat as done
// Remove: DELETE _doc/{id}?refresh=wait_for, 404 is fine
// Search:
//   should (at least 1): multi_match best_fields, operator and, fields title^3, fileName^2, text
//                        + if fuzzy: fuzziness AUTO, prefix_length 1, max_expansions 25
//                        multi_match bool_prefix, same fields (finds a half typed last word)
//   from/size from page, track_total_hits, sort _score desc then documentId asc
//   highlight on text: one fragment of 200, pre_tags and post_tags empty, snippet cut at 500
// Errors: 400/401/403 -> SearchException("SearchConfigurationError", retryable false);
//   other errors, timeout, shard failures, bad JSON -> SearchException("SearchUnavailable", true)
