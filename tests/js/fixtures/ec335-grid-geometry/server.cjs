// Serves the exact EC-335 catalog assets for isolated browser geometry checks.
const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');

const fixture = __dirname;
const source = path.resolve(fixture, '../../../../src/KnOwl.WebUI.Shell/wwwroot');
const routes = {
    '/': [path.join(fixture, 'index.html'), 'text/html'],
    '/actual': [path.join(fixture, 'actual.html'), 'text/html'],
    '/knowl-catalog.css': [path.join(source, 'css/knowl-catalog.css'), 'text/css'],
    '/knowl-catalog.js': [path.join(source, 'js/knowl-catalog.js'), 'text/javascript'],
    '/knowl-catalog-order.js': [path.join(source, 'js/knowl-catalog-order.js'), 'text/javascript'],
    '/ag-grid.js': [path.join(source, 'vendor/ag-grid/ag-grid-community.min.js'), 'text/javascript']
};

http.createServer((request, response) => {
    const route = routes[request.url];
    if (!route) { response.writeHead(404); response.end(); return; }
    response.setHeader('Content-Type', route[1]);
    fs.createReadStream(route[0]).pipe(response);
}).listen(5277, '127.0.0.1');
