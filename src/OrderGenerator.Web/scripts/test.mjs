// Runs `vitest run` (extra arguments are forwarded).
// On Windows, a working directory with a lower-case drive letter ("c:\..."), as some terminals open it,
// makes Vitest load two copies of its runner and every suite fails ("failed to find the current suite").
// Starting Vitest (and its working directory) with an upper-case drive letter avoids it.
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const upperDrive = (path) => path.replace(/^[a-z]:/, (drive) => drive.toUpperCase())
const cwd = upperDrive(process.cwd())
const vitest = upperDrive(fileURLToPath(new URL('../node_modules/vitest/vitest.mjs', import.meta.url)))

const result = spawnSync(process.execPath, [vitest, 'run', ...process.argv.slice(2)], { cwd, stdio: 'inherit' })
process.exit(result.status ?? 1)
