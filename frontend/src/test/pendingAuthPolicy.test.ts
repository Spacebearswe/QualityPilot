/// <reference types="node" />

import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'

type Rule = {
  route: string
  methods?: string[]
  allowedRoles?: string[]
  statusCode?: number
}

const config = JSON.parse(
  readFileSync(
    resolve(process.cwd(), 'public', 'staticwebapp.config.json'),
    'utf8',
  ),
) as {
  routes: Rule[]
  navigationFallback: { exclude: string[] }
  platform: { apiRuntime: string }
}

function match(path: string, method: string) {
  return config.routes.find((rule) => {
    const pathMatches = rule.route.endsWith('*')
      ? path.startsWith(rule.route.slice(0, -1))
      : path === rule.route
    return pathMatches && (!rule.methods || rule.methods.includes(method))
  })
}

describe('Static Web Apps API policy', () => {
  it.each([
    '/api/products',
    '/api/approvals',
    '/api/approval-types/1',
    '/api/product-parts/3/documents',
  ])('requires an assigned role to read %s', (path) => {
    expect(match(path, 'GET')?.allowedRoles).toEqual([
      'reader',
      'editor',
      'approver',
      'admin',
    ])
  })

  it.each(['POST', 'PUT', 'DELETE'])(
    'limits product %s to editor and admin',
    (method) => {
      expect(match('/api/products/1', method)?.allowedRoles).toEqual([
        'editor',
        'admin',
      ])
    },
  )

  it.each([
    '/api/approvals',
    '/api/approvals/1',
    '/api/approval-types',
    '/api/approval-types/1',
  ])('limits approval changes on %s to approver and admin', (path) => {
    for (const method of ['POST', 'PUT', 'DELETE']) {
      expect(match(path, method)?.allowedRoles).toEqual(['approver', 'admin'])
    }
  })

  it.each(['PATCH', 'OPTIONS', 'TRACE', 'CONNECT'])(
    'denies unsupported %s requests',
    (method) => {
      expect(match('/api/products/1', method)?.allowedRoles).toEqual([
        'reserved_no_api_access',
      ])
      expect(match('/api/products/1', method)?.statusCode).toBe(404)
    },
  )

  it('denies the API root and excludes API and auth routes from the SPA fallback', () => {
    expect(match('/api', 'GET')?.allowedRoles).toEqual([
      'reserved_no_api_access',
    ])
    expect(match('/api', 'GET')?.statusCode).toBe(404)
    expect(config.navigationFallback.exclude).toEqual(
      expect.arrayContaining(['/api', '/api/*', '/.auth/*']),
    )
    expect(config.platform.apiRuntime).toBe('dotnet-isolated:10.0')
  })

  it.each(['anonymous', 'authenticated'])(
    'does not grant access to the built-in %s role',
    (role) => {
      for (const [path, method] of [
        ['/api/products', 'GET'],
        ['/api/products', 'POST'],
        ['/api/approvals', 'POST'],
      ]) {
        expect(match(path, method)?.allowedRoles).not.toContain(role)
      }
    },
  )

  it('blocks the preconfigured GitHub login', () => {
    expect(match('/.auth/login/github', 'GET')?.statusCode).toBe(404)
  })
})
