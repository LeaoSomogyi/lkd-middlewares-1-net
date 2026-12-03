// k6 - custo do pipeline de middlewares
// -----------------------------------------------------------------------------
// Script IDÊNTICO nos repos lkd-middlewares-1-java e lkd-middlewares-1-net.
// Só muda o ambiente (variáveis):
//   BASE_URL    URL do app            (default http://localhost:8080)
//   API_KEY     chave para o setup    (default lkd-demo-key)
//   STACK       nome do arquivo final (default: o "stack" devolvido por /api/pipeline/trace)
//   RESULTS_DIR pasta do summary JSON (default perf/results)
//
// Objetivo: medir o CUSTO DO PIPELINE (Correlation Id + Timing + API Key + ProblemDetails)
// em requisições simples, NÃO fazer um benchmark definitivo entre as stacks.
// -----------------------------------------------------------------------------
import http from 'k6/http';
import { check, sleep } from 'k6';
import { textSummary } from 'https://jslib.k6.io/k6-summary/0.1.0/index.js';

const BASE_URL = (__ENV.BASE_URL || 'http://localhost:8080').replace(/\/$/, '');
const API_KEY = __ENV.API_KEY || 'lkd-demo-key';
const RESULTS_DIR = (__ENV.RESULTS_DIR || 'perf/results').replace(/\/$/, '');
const PRODUCTS = 50;

export const options = {
  setupTimeout: '120s',
  scenarios: {
    pipeline: {
      executor: 'constant-vus',
      vus: 50,
      duration: '30s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{endpoint:get-product}': ['p(95)<250'],
    'http_req_duration{endpoint:trace}': ['p(95)<250'],
  },
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)'],
};

function waitUntilHealthy() {
  for (let i = 0; i < 60; i++) {
    const res = http.get(`${BASE_URL}/health`, { tags: { endpoint: 'setup' } });
    if (res.status === 200) {
      return;
    }
    sleep(1);
  }
  throw new Error(`App não respondeu em ${BASE_URL}/health`);
}

export function setup() {
  waitUntilHealthy();

  const ids = [];
  const runId = Date.now();
  for (let i = 0; i < PRODUCTS; i++) {
    const payload = JSON.stringify({
      name: `Produto k6 ${i}`,
      sku: `K6-${runId}-${i}`,
      price: Number((10 + i * 1.5).toFixed(2)),
      stock: 100 + i,
    });
    const res = http.post(`${BASE_URL}/api/products`, payload, {
      headers: { 'Content-Type': 'application/json', 'X-Api-Key': API_KEY },
      tags: { endpoint: 'setup' },
    });
    if (res.status !== 201) {
      throw new Error(`Falha ao criar produto (${res.status}): ${res.body}`);
    }
    ids.push(res.json('id'));
  }

  const trace = http.get(`${BASE_URL}/api/pipeline/trace`, { tags: { endpoint: 'setup' } });
  const stack = trace.status === 200 ? trace.json('stack') : 'unknown';

  return { ids, stack };
}

export default function (data) {
  const id = data.ids[Math.floor(Math.random() * data.ids.length)];

  const product = http.get(`${BASE_URL}/api/products/${id}`, {
    tags: { endpoint: 'get-product', name: 'GET /api/products/{id}' },
  });
  check(product, {
    'product 200': (r) => r.status === 200,
    'product has X-Correlation-Id': (r) => !!r.headers['X-Correlation-Id'],
  });

  const trace = http.get(`${BASE_URL}/api/pipeline/trace`, {
    tags: { endpoint: 'trace', name: 'GET /api/pipeline/trace' },
  });
  check(trace, {
    'trace 200': (r) => r.status === 200,
  });
}

export function handleSummary(data) {
  const stack = __ENV.STACK || (data.setup_data && data.setup_data.stack) || 'unknown';
  return {
    stdout: textSummary(data, { indent: ' ', enableColors: true }),
    [`${RESULTS_DIR}/summary-${stack}.json`]: JSON.stringify(data, null, 2),
  };
}
