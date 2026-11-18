/**
 * Every paid APS call goes through here (F9, N2): `check` before the call, `record` as soon as APS has
 * accepted it (with its URN or work item id), `settle` with the measured units once it has finished.
 * The budget counts only tokens beyond the month's free units; the default budget, 0, means "free tier only".
 */
import type { UsageReport } from '../../shared/api.ts';
import { paidTokens, type PaidApi, type Rates } from '../../shared/rates.ts';
import type { Store } from './store.ts';

export type BudgetCheck = { ok: true } | { ok: false; message: string };

export interface UsageMeter {
  check(api: PaidApi): BudgetCheck;
  /** Logs an accepted call with its estimated units; returns the usage row's id. */
  record(api: PaidApi, jobId: number | null, reference: string | null): number;
  settle(usageId: number, units: number): void;
  report(): UsageReport;
}

const API_NAMES: Record<PaidApi, string> = { modelDerivative: 'Model Derivative', automation: 'Design Automation' };

/** First instant of the current calendar month, UTC. */
export function monthStart(nowMs: number): string {
  const d = new Date(nowMs);
  return new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1)).toISOString();
}

export function createUsageMeter(store: Store, rates: Rates, budgetTokens: number, now: () => number = Date.now): UsageMeter {
  const unitsThisMonth = (api: PaidApi) =>
    store.usageSince(monthStart(now())).filter((r) => r.api === api).reduce((sum, r) => sum + r.units, 0);

  const totalPaid = (extra?: { api: PaidApi; units: number }) =>
    (['modelDerivative', 'automation'] as const).reduce(
      (sum, api) => sum + paidTokens(rates, api, unitsThisMonth(api) + (extra?.api === api ? extra.units : 0)), 0);

  return {
    check(api) {
      const after = totalPaid({ api, units: rates.estimateUnits[api] });
      if (after <= budgetTokens + 1e-9) {
        return { ok: true };
      }
      const used = unitsThisMonth(api);
      const limit = rates.freeUnitsPerMonth[api];
      return {
        ok: false,
        message: budgetTokens === 0
          ? `Budget reached: ${API_NAMES[api]} has used ${round(used)} of the ${limit} free ${rates.unit[api]}s this month, and the budget is free tier only (BUDGET_TOKENS=0).`
          : `Budget reached: this call would bring paid use to ${round(after)} of the ${budgetTokens} tokens allowed this month.`,
      };
    },

    record(api, jobId, reference) {
      const id = store.addUsage({ api, jobId, units: rates.estimateUnits[api], reference }, new Date(now()).toISOString());
      if (rates.unit[api] === 'job') {
        store.settleUsage(id, 1); // a translation is one job: known at once, nothing to measure later
      }
      return id;
    },

    settle: (usageId, units) => store.settleUsage(usageId, units),

    report() {
      const start = monthStart(now());
      const rows = store.usageSince(start);
      const apis = Object.fromEntries((['modelDerivative', 'automation'] as const).map((api) => {
        const units = rows.filter((r) => r.api === api).reduce((sum, r) => sum + r.units, 0);
        return [api, { units: round(units), freeUnits: rates.freeUnitsPerMonth[api], unit: rates.unit[api], paidTokens: round(paidTokens(rates, api, units)) }];
      })) as UsageReport['apis'];
      return {
        month: start.slice(0, 7),
        budgetTokens,
        paidTokens: round(apis.modelDerivative.paidTokens + apis.automation.paidTokens),
        ratesChecked: rates.checked,
        apis,
        rows,
      };
    },
  };
}

const round = (n: number) => Math.round(n * 100) / 100;
