// @vitest-environment node
import { createServer as createHttpServer, type Server } from 'node:http'
import type { AddressInfo } from 'node:net'
import { fileURLToPath } from 'node:url'
import { createServer, type ViteDevServer } from 'vite'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'

interface Received {
  backend: string
  method?: string
  url?: string
  key?: string | string[]
  body: string
}

/** A backend that answers with what it received. */
function startBackend(name: string): Promise<Server> {
  const server = createHttpServer((request, response) => {
    let body = ''
    request.on('data', (chunk) => (body += chunk))
    request.on('end', () => {
      const received: Received = {
        backend: name,
        method: request.method,
        url: request.url,
        key: request.headers['idempotency-key'],
        body,
      }
      response.setHeader('Content-Type', 'application/json')
      response.end(JSON.stringify(received))
    })
  })
  return new Promise((resolve) => server.listen(0, '127.0.0.1', () => resolve(server)))
}

const address = (server: Server) => `http://127.0.0.1:${(server.address() as AddressInfo).port}`

describe('Vite proxy (vite.config.ts)', () => {
  let generator: Server
  let accumulator: Server
  let vite: ViteDevServer
  let base: string

  beforeAll(async () => {
    generator = await startBackend('generator')
    accumulator = await startBackend('accumulator')
    // Read when the configuration is loaded, as Docker Compose sets them.
    process.env.GENERATOR_PROXY_TARGET = address(generator)
    process.env.ACCUMULATOR_PROXY_TARGET = address(accumulator)
    vite = await createServer({
      root: fileURLToPath(new URL('..', import.meta.url)),
      logLevel: 'silent',
      server: { host: '127.0.0.1', port: 0, strictPort: false, watch: null },
    })
    await vite.listen()
    base = `http://127.0.0.1:${(vite.httpServer!.address() as AddressInfo).port}`
  })

  afterAll(async () => {
    await vite.close()
    delete process.env.GENERATOR_PROXY_TARGET
    delete process.env.ACCUMULATOR_PROXY_TARGET
    generator.closeAllConnections()
    accumulator.closeAllConnections()
    await Promise.all([generator, accumulator].map((server) => new Promise((resolve) => server.close(resolve))))
  })

  it('given an order, when posted to /api/generator, then reaches /api/orders on the OrderGenerator unchanged', async () => {
    const response = await fetch(`${base}/api/generator/orders?trace=1`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': 'b5f0c3a2-1d4e-4f6a-8b7c-9d0e1f2a3b4c' },
      body: '{"symbol":"PETR4"}',
    })

    expect(await response.json()).toEqual({
      backend: 'generator',
      method: 'POST',
      url: '/api/orders?trace=1',
      key: 'b5f0c3a2-1d4e-4f6a-8b7c-9d0e1f2a3b4c',
      body: '{"symbol":"PETR4"}',
    })
  })

  it('given the exposure, when requested from /api/accumulator, then reaches /api/exposures on the OrderAccumulator', async () => {
    const response = await fetch(`${base}/api/accumulator/exposures`)

    expect(await response.json()).toMatchObject({ backend: 'accumulator', method: 'GET', url: '/api/exposures' })
  })

  it('given the former route, when requested, then it is not forwarded to any backend', async () => {
    const response = await fetch(`${base}/api/orders`, { method: 'POST' })

    expect(response.status).toBe(404)
  })

  it('given a stopped backend, when requested, then the proxy answers 502', async () => {
    accumulator.closeAllConnections()
    await new Promise((resolve) => accumulator.close(resolve))

    const response = await fetch(`${base}/api/accumulator/exposures`)

    expect(response.status).toBe(502)
  })
})
