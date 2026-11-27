// Account names by id, for the pages that show reports (spec/06 §4, §6): GET /users, once per page.
import type { Api } from './api'
import type { Account } from './types'

export async function loadAccounts(api: Api): Promise<Map<string, Account>> {
  const result = await api<Account[]>('GET', '/users')
  return new Map((result.ok && result.body ? result.body : []).map((account) => [account.id, account]))
}

export function nameOf(accounts: Map<string, Account>, id: string): string {
  return accounts.get(id)?.displayName ?? 'unknown user'
}
