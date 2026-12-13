// Queue "ocr":
// load document (stop if gone or StorageKey differs) -> read file -> OCR
// -> reload and check StorageKey again -> save OcrText, OcrDone
// -> publish "indexing" and "summary". OCR error: set Failed.
