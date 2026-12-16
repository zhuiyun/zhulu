'use strict';
const fs = require('node:fs'), path = require('node:path');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const Sim = eval(html.match(/<script id="sim">([\s\S]*?)<\/script>/)[1] + '\nSim;');
const g = Sim.createGame();
let out = '';
for (let gy = 0; gy < Sim.GH; gy++) {
  let row = '';
  for (let gx = 0; gx < Sim.GW; gx++) row += g.grid[gy * Sim.GW + gx] ? '~' : '.';
  out += row + '\n';
}
console.log(out);
console.log('path', JSON.stringify(Sim.buildPath(g, 300, 1300, 1900, 200)));
