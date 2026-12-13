// PURPOSE: every size limit in one static class "Limits", so controllers, services and DB agree.
//
//   MaxFileBytes            25 MiB   one uploaded file
//   MaxRequestBytes         27 MiB   whole multipart request (nginx.conf uses the same 27m)
//   MaxFileNameCharacters   255      file name and title
//   MaxCategoryName         100
//   MaxTagName              100
//   MaxTagDescription       1000
//   MaxTagsPerDocument      50
//   MaxOcrTextCharacters    1 000 000
//   MaxSummaryCharacters    4000
//   MaxSearchQuery          200
//   MaxSearchPageSize       100
//   MaxSearchResultWindow   10 000   page * pageSize must not exceed this
