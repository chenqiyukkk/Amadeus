'use strict';

const fs = require('node:fs');
const { join, dirname } = require('node:path');
const { createHash } = require('node:crypto');
const { buildSync } = require('esbuild');
const project = join(__dirname, '..', '..');
const pack = join(project, 'art-review', 'Amadeus-Kurisu');
const out = join(__dirname, 'runtime');
const manifest = JSON.parse(fs.readFileSync(join(pack, 'manifest.json'), 'utf8'));
const three = dirname(dirname(require.resolve('three')));
const dependencies = require('./package.json');
for (const [path, expected] of [[join(three, 'package.json'), dependencies.dependencies.three],
  [require.resolve('esbuild/package.json'), dependencies.devDependencies.esbuild]]) {
  if (require(path).version !== expected) throw Error('Unexpected build dependency: ' + path);
}
fs.mkdirSync(out, { recursive: true });
const levels = { lite: 'Kurisu-Lite.glb', lab: 'Kurisu-Lab.glb' };
for (const [level, filename] of Object.entries(levels)) {
  const source = 'mesh/' + filename;
  const bytes = fs.readFileSync(join(pack, source));
  const sha = createHash('sha256').update(bytes).digest('hex');
  if (manifest.files.find(f => f.path === source)?.sha256 !== sha) throw Error('Model hash mismatch: ' + source);
  // Classic scripts also load from file://. No server, XHR or relaxed CORS.
  const target = join(out, level + '.js');
  if (!fs.existsSync(target) || !fs.readFileSync(target, 'utf8').startsWith('// ' + sha)) {
    fs.writeFileSync(target, '// ' + sha + '\nwindow.__kurisuSource="' + bytes.toString('base64') + '";\n');
  }
  console.log(filename, bytes.length, sha);
}
fs.copyFileSync(join(project, 'desktop', 'wallpaper', 'dusk.png'), join(out, 'dusk.png'));
fs.copyFileSync(join(three, 'LICENSE'), join(out, 'THREE-LICENSE.txt'));
buildSync({
  absWorkingDir: __dirname,
  entryPoints: ['src/main.js'],
  outfile: 'runtime/kurisu.js',
  bundle: true, format: 'iife', platform: 'browser', target: 'chrome110',
  minify: true, legalComments: 'eof',
  nodePaths: [dirname(three)],
  banner: { js: '/* Three.js r180, MIT. See THREE-LICENSE.txt. */' },
});
console.log('Compiled offline renderer.');
