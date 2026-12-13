// Loopback-only development bridge. Never expose this proxy to a network.
const http = require('node:http');
http.createServer((request, response) => {
  const headers = { ...request.headers, 'x-forwarded-proto': 'https', 'x-forwarded-for': '127.0.0.1' };
  const upstream = http.request({ hostname: '127.0.0.1', port: 18080, path: request.url, method: request.method, headers }, incoming => {
    response.writeHead(incoming.statusCode, incoming.headers); incoming.pipe(response);
  });
  upstream.on('error', () => { if (!response.headersSent) { response.writeHead(502); response.end(); } else response.destroy(); });
  request.pipe(upstream);
}).listen(18081, '127.0.0.1');
