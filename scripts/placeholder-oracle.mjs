// Runs the reference BlurHash and ThumbHash implementations, as published on npm, over raw RGBA pixels: the oracle
// scripts/visual-references.py `placeholders` calls. Never run by a test; never given Pragmatic code.
//
//   node scripts/placeholder-oracle.mjs <blurhash package dir> <thumbhash package dir> <job.json>
//
// The job lists { name, rgba (a file of width * height * 4 bytes), width, height, blurhash: [[x, y], ...], decode: [hash, ...],
// thumbhash }. For each entry it prints the BlurHash of each component count, the 32 x 32 pixels each hash in `decode` decodes
// to, and, when asked, the ThumbHash (base64), the pixels it decodes to, its average colour and its aspect ratio. Pixels go
// out as base64.
import { readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

const [blurhashDir, thumbhashDir, jobPath] = process.argv.slice(2)
const blurhash = createRequire(import.meta.url)(join(blurhashDir, 'dist', 'index.js'))
const thumbhash = await import(pathToFileURL(join(thumbhashDir, 'thumbhash.js')).href)

const results = {}
for (const entry of JSON.parse(readFileSync(jobPath, 'utf8'))) {
  const rgba = new Uint8ClampedArray(readFileSync(entry.rgba))
  const result = { blurhash: {}, decoded: {} }
  for (const [x, y] of entry.blurhash)
    result.blurhash[`${x}x${y}`] = blurhash.encode(rgba, entry.width, entry.height, x, y)
  for (const hash of entry.decode)
    result.decoded[hash] = Buffer.from(blurhash.decode(hash, 32, 32)).toString('base64')
  if (entry.thumbhash) {
    const hash = thumbhash.rgbaToThumbHash(entry.width, entry.height, rgba)
    const image = thumbhash.thumbHashToRGBA(hash)
    result.thumbhash = {
      hash: Buffer.from(hash).toString('base64'),
      width: image.w,
      height: image.h,
      decoded: Buffer.from(image.rgba).toString('base64'),
      average: thumbhash.thumbHashToAverageRGBA(hash),
      aspectRatio: thumbhash.thumbHashToApproximateAspectRatio(hash),
    }
  }
  results[entry.name] = result
}
process.stdout.write(JSON.stringify(results))
