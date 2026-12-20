import { registerHooks, createRequire } from 'node:module';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
const require = createRequire(join(process.cwd(),'package.json'));
const ts = require('typescript');
registerHooks({
  resolve(specifier, context, nextResolve) {
    try { return nextResolve(specifier, context); }
    catch (err) {
      if (err.code !== 'ERR_MODULE_NOT_FOUND' || !specifier.startsWith('./') && !specifier.startsWith('../')) throw err;
      return nextResolve(specifier + '.ts', context);
    }
  },
  load(url, context, nextLoad) {
    if (!url.endsWith('.ts') || !url.startsWith('file:') || url.includes('/node_modules/')) return nextLoad(url, context);
    const source = readFileSync(new URL(url),'utf8');
    return {format:'module', source:ts.transpileModule(source,{compilerOptions:{module:ts.ModuleKind.ESNext,target:ts.ScriptTarget.ES2022}}).outputText,shortCircuit:true};
  },
});
