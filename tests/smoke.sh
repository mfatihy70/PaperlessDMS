#!/usr/bin/env bash
# End-to-end test of every use case against the running containers
set -euo pipefail
API=${API:-http://localhost/api}
ok()   { echo "PASS $1"; }
fail() { echo "FAIL $1"; exit 1; }
id()   { grep -o '"id":"\?[^",}]*' | head -1 | sed 's/.*://; s/"//g'; }

CAT=$(curl -sf -H 'Content-Type: application/json' -d "{\"name\":\"Smoke $RANDOM\"}" $API/categories | id) || fail "create category"
ok "create category"
DOC=$(curl -sf -F "file=@$(dirname "$0")/HelloWorld.pdf;filename=smoke.pdf" -F categoryId=$CAT $API/documents | id) || fail "upload"
ok "upload"

for i in $(seq 30); do
  curl -sf $API/documents/$DOC/text | grep -qi hello && break
  [ $i = 30 ] && fail "OCR and indexing (see: docker compose logs ocr-worker indexer)"
  sleep 2
done
ok "OCR and indexing"

curl -sf "$API/documents/search?q=Hello" | grep -q $DOC && ok "full-text search" || fail "full-text search"
curl -sf "$API/documents/search?q=Wrold" | grep -q $DOC && ok "fuzzy search" || fail "fuzzy search"
curl -sf $API/documents/$DOC/file | cmp -s - "$(dirname "$0")/HelloWorld.pdf" && ok "download" || fail "download"
curl -sf -X PUT -H 'Content-Type: application/json' -d "{\"title\":\"Renamed\",\"categoryId\":$CAT}" $API/documents/$DOC | grep -q Renamed && ok "update metadata" || fail "update metadata"
CODE=$(curl -s -o /dev/null -w '%{http_code}' -F "file=@$0;filename=x.pdf" $API/documents)
[ $CODE = 400 ] && ok "reject non-PDF" || fail "reject non-PDF ($CODE)"
curl -sf -X DELETE $API/documents/$DOC && curl -sf -X DELETE $API/categories/$CAT && ok "delete" || fail "delete"
[ $(curl -s -o /dev/null -w '%{http_code}' $API/documents/$DOC) = 404 ] && ok "document is gone" || fail "document is gone"
