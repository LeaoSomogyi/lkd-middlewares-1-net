#!/usr/bin/env bash
# Smoke test do contrato HTTP — IDÊNTICO nos repos -java e -net.
# Uso: BASE_URL=http://localhost:8081 ./scripts/smoke.sh
set -euo pipefail
BASE_URL="${BASE_URL:-http://localhost:8080}"
API_KEY="${API_KEY:-lkd-demo-key}"
fail() { echo "❌ $1"; exit 1; }
ok()   { echo "✅ $1"; }

echo "Aguardando $BASE_URL/health ..."
for i in $(seq 1 60); do
  if curl -fsS "$BASE_URL/health" >/dev/null 2>&1; then break; fi
  sleep 2
  [ "$i" = 60 ] && fail "app não respondeu /health em 120s"
done
ok "/health"

hdr=$(mktemp); body=$(mktemp)

code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' "$BASE_URL/api/pipeline/trace")
[ "$code" = 200 ] || fail "trace devolveu $code"
grep -qi '^x-correlation-id:' "$hdr" || fail "trace sem header X-Correlation-Id"
grep -qi '^x-elapsed-ms:' "$hdr" || fail "trace sem header X-Elapsed-Ms"
jq -e '.steps | length >= 4' "$body" >/dev/null || fail "trace com menos de 4 steps: $(cat "$body")"
ok "trace: $(jq -c .steps "$body")"

code=$(curl -s -o /dev/null -w '%{http_code}' -H 'X-Correlation-Id: smoke-123' "$BASE_URL/api/pipeline/trace" -D "$hdr")
grep -qi '^x-correlation-id: smoke-123' "$hdr" || fail "correlation id recebido não foi propagado"
ok "correlation id propagado"

payload='{"name":"Teclado","sku":"KB-001","price":199.90,"stock":10}'
code=$(curl -s -o "$body" -w '%{http_code}' -X POST -H 'Content-Type: application/json' -d "$payload" "$BASE_URL/api/products")
[ "$code" = 401 ] || fail "POST sem api key devolveu $code (esperado 401)"
jq -e '.status == 401 and (.correlationId | length > 0)' "$body" >/dev/null || fail "401 não é ProblemDetails com correlationId: $(cat "$body")"
ok "POST sem api key -> 401 ProblemDetails"

code=$(curl -s -o "$body" -w '%{http_code}' -X POST -H 'Content-Type: application/json' -H "X-Api-Key: $API_KEY" -d '{"name":"","sku":"","price":0,"stock":-1}' "$BASE_URL/api/products")
[ "$code" = 400 ] || fail "POST inválido devolveu $code (esperado 400)"
jq -e '.errors.name and .errors.price and .errors.stock' "$body" >/dev/null || fail "400 sem errors camelCase: $(cat "$body")"
ok "POST inválido -> 400 com errors"

code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X POST -H 'Content-Type: application/json' -H "X-Api-Key: $API_KEY" -d "$payload" "$BASE_URL/api/products")
[ "$code" = 201 ] || fail "POST válido devolveu $code: $(cat "$body")"
grep -qi '^location:' "$hdr" || fail "201 sem header Location"
id=$(jq -r .id "$body")
ok "POST -> 201 (id $id)"

code=$(curl -s -o "$body" -w '%{http_code}' "$BASE_URL/api/products/$id")
[ "$code" = 200 ] || fail "GET por id devolveu $code"
jq -e '.name == "Teclado" and .stock == 10 and (.createdAt | endswith("Z"))' "$body" >/dev/null || fail "GET com formato inesperado: $(cat "$body")"
ok "GET por id -> 200 $(cat "$body")"

code=$(curl -s -o "$body" -w '%{http_code}' "$BASE_URL/api/products/000000000000000000000000")
[ "$code" = 404 ] || fail "GET inexistente devolveu $code"
ok "GET inexistente -> 404"

code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' "$BASE_URL/api/pipeline/boom")
[ "$code" = 500 ] || fail "boom devolveu $code"
grep -qi '^content-type: application/problem+json' "$hdr" || fail "500 não é application/problem+json"
grep -qi '^x-correlation-id:' "$hdr" || fail "500 sem X-Correlation-Id"
ok "boom -> 500 ProblemDetails"

code=$(curl -s -o /dev/null -w '%{http_code}' -X DELETE -H "X-Api-Key: $API_KEY" "$BASE_URL/api/products/$id")
[ "$code" = 204 ] || fail "DELETE devolveu $code"
ok "DELETE -> 204"

code=$(curl -s -o "$body" -w '%{http_code}' "$BASE_URL/openapi/v1.json")
[ "$code" = 200 ] || fail "openapi devolveu $code"
jq -e '.paths["/api/products"] and .components.securitySchemes.ApiKey' "$body" >/dev/null || fail "openapi sem /api/products ou sem esquema ApiKey"
ok "openapi"

code=$(curl -s -L -o /dev/null -w '%{http_code}' "$BASE_URL/swagger")
[ "$code" = 200 ] || fail "swagger ui devolveu $code"
ok "swagger ui"

echo "🎉 smoke test OK em $BASE_URL"
