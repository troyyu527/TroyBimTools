/**
 * What the app's paid APS calls cost, and how many it allows itself on the Free plan each month (F9, N2).
 * Dated: re-check before completion and before any paid plan. Sources are in PLAN.md and .ai/notes/aps-facts.md.
 */

export type PaidApi = 'modelDerivative' | 'automation';

export interface Rates {
  /** Date the numbers were checked. */
  checked: string;
  /** Flex tokens per unit if the call were paid: per translation job, per processing minute. */
  tokensPerUnit: Record<PaidApi, number>;
  /** The unit each API is metered in. */
  unit: Record<PaidApi, 'job' | 'minute'>;
  /**
   * Units per calendar month (UTC) the app spends before it counts anything as paid. Autodesk doesn't
   * publish the Free plan's caps in readable form, so these are the app's own, deliberately small limits;
   * on the Free plan, going over Autodesk's real cap only suspends the API until next month.
   */
  freeUnitsPerMonth: Record<PaidApi, number>;
  /** Units written down before a call, replaced by the real figure afterwards (work items only). */
  estimateUnits: Record<PaidApi, number>;
}

export const RATES: Rates = {
  checked: '2026-11-17',
  // Model Derivative: 0.5 (simple) or 1 (complex) token per job; a Revit model counts as complex.
  // Automation: 2 tokens per processing hour.
  tokensPerUnit: { modelDerivative: 1, automation: 2 / 60 },
  unit: { modelDerivative: 'job', automation: 'minute' },
  freeUnitsPerMonth: { modelDerivative: 20, automation: 120 },
  // A HealthCheck work item on the sample model took 1.5 minutes (Step 2); estimate on the safe side.
  estimateUnits: { modelDerivative: 1, automation: 3 },
};

/** Tokens a month's use would cost beyond the free units, per API (0 while within them). */
export function paidTokens(rates: Rates, api: PaidApi, unitsThisMonth: number): number {
  return Math.max(0, unitsThisMonth - rates.freeUnitsPerMonth[api]) * rates.tokensPerUnit[api];
}
