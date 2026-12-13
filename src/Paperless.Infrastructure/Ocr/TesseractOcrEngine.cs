// IOcrEngine. OcrOptions record at the top: Languages "deu+eng", tool paths (tesseract, pdfinfo,
// pdftoppm, pdftotext), TimeoutSeconds 120, MaxPages 25, MaxTextCharacters 1 000 000,
// RenderDimension 3500, MaxImagePixels 25 000 000.
//
// Detect the format from the FIRST BYTES, not the content type:
//   %PDF- | PNG | JPEG | ZIP with word/document.xml = docx | ZIP with content.xml and ODT mimetype
//   | valid UTF-8/UTF-16 without control characters = txt
//   | else OcrException("UnsupportedDocumentFormat")
//
// docx: read word/document.xml + header, footer, footnotes, endnotes; odt: content.xml.
//       XmlReader with DTD prohibited; paragraphs/rows/breaks -> newline, tabs -> tab.
//       Limit the unpacked size (MaxTextCharacters * 16). Language "native", 1 page.
// txt:  decode strictly (BOM aware). Language "native", 1 page.
// png/jpg: check pixel size from the header BEFORE running tools ("OcrImageLimitExceeded").
// pdf:  pdfinfo: "Encrypted: yes" -> "EncryptedDocument"; more than MaxPages ->
//       "OcrPageLimitExceeded". Try pdftotext -layout first; if it finds letters/digits, use it.
//       Otherwise per page: pdftoppm -gray -png -scale-to 3500, then tesseract --oem 1 --psm 3.
//       Under 32 letters/digits: try --psm 12 too and keep the better result.
//       Pages are separated by a blank line.
//
// Running tools: ProcessStartInfo with ArgumentList (no shell), LC_ALL=C, OMP_THREAD_LIMIT=2,
// read stdout/stderr (capped at 64 K), kill the whole process tree on timeout.
// Always delete the temp folder.
// Errors: timeout -> "OcrTimeout" (retryable); tool missing or IO -> "OcrUnavailable" (retryable);
// non-zero exit, broken XML/encoding -> "InvalidDocument"; too much text -> "OcrTextLimitExceeded".
//
// Also a method CheckDependenciesAsync (tools exist, languages installed), called at Worker start.
