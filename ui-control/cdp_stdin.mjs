import fs from 'node:fs';
import { pathToFileURL } from 'node:url';

// Reuse the installed CDP driver without Windows' command-line length limit.
const [driver, target] = process.argv.slice(2);
if (!driver || !target) throw new Error('driver and target required');
const expression = fs.readFileSync(0, 'utf8');
process.argv = [process.execPath, driver, 'eval', expression, '--target-id', target];
await import(pathToFileURL(driver).href);
