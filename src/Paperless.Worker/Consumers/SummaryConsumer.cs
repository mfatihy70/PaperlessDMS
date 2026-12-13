// Queue "summary" (not started when GenAI is disabled).
//   TryClaim(Summarization) -> load OcrText -> ISummaryGenerator.GenerateAsync
//   -> if JobId still current: save summary, language, provider, model, SummarizedAt, Succeed()
//   SummaryException -> Summarization.Fail(...); finally failed -> dead queue
//   A GenAI error never touches the file, the OCR text or the search index.
