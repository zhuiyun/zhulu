'use strict';
// 把 index.html 里的两段脚本抽出来做语法检查（不执行）。
const fs = require('node:fs'), path = require('node:path'), os = require('node:os');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
let bad = 0;
for (const id of ['sim', 'ui']) {
  const m = html.match(new RegExp('<script id="' + id + '">([\\s\\S]*?)</script>'));
  if (!m) { console.error('✗ 找不到脚本块', id); bad++; continue; }
  const f = path.join(os.tmpdir(), 'tiechao-' + id + '.cjs');
  fs.writeFileSync(f, m[1]);
  try { new (require('node:vm').Script)(m[1], { filename: id + '.js' }); console.log('✓ 语法通过：' + id + '（' + m[1].split('\n').length + ' 行）'); }
  catch (e) { console.error('✗ 语法错误：' + id + '\n' + e.message); bad++; }
}
const tags = ['top', 'mini', 'tools', 'side', 'banner', 'toast', 'camp', 'cards', 'help', 'end', 'toastText', 'btnUndo',
  'silver', 'pts', 'clock', 'lead', 'btnView', 'btnPause', 'btnHelp', 'btnAtk', 'btnDef', 'btnGo', 'btnAgain',
  'endTitle', 'endText'];
const ids = new Set([...html.matchAll(/id="([^"]+)"/g)].map(x => x[1]));
for (const t of tags) if (!ids.has(t)) { console.error('✗ 缺少元素 #' + t); bad++; }
const used = new Set([...html.matchAll(/\$\('([^']+)'\)/g)].map(x => x[1]));
for (const u of used) if (!ids.has(u)) { console.error('✗ 脚本引用了不存在的 #' + u); bad++; }
console.log(bad ? '检查未通过' : '脚本语法与元素引用检查通过');
process.exit(bad ? 1 : 0);
