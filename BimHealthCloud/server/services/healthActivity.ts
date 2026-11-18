/** The HealthCheck activity: Revit 2025 opens the model, the bundle scans it with the given rules. */
import { fileURLToPath } from 'node:url';
import type { ActivitySpec } from './designAutomation.ts';

export const ENGINE = 'Autodesk.Revit+2025';
export const BUNDLE_ID = 'HealthBundle';
export const ACTIVITY_ID = 'HealthCheck';
export const ALIAS = 'prod';

/** The zip `npm run bundle` builds. */
export const BUNDLE_ZIP = fileURLToPath(new URL('../../bundle/bin/HealthBundle.zip', import.meta.url));

/** The Model Health Checker's own default rules: one rule file for the add-in and the cloud (Step 5 adds rule sets). */
export const DEFAULT_RULES = fileURLToPath(new URL('../../../ModelHealthChecker/DefaultRules/default-rules.json', import.meta.url));

/** The activity's argument names; the bundle's ScanJob uses the same local file names. */
export const ARGS = { model: 'rvtFile', rules: 'rules', result: 'result' } as const;

export function healthCheckActivity(nickname: string): ActivitySpec {
  return {
    id: ACTIVITY_ID,
    engine: ENGINE,
    appbundles: [`${nickname}.${BUNDLE_ID}+${ALIAS}`],
    commandLine: [`$(engine.path)\\\\revitcoreconsole.exe /i "$(args[${ARGS.model}].path)" /al "$(appbundles[${BUNDLE_ID}].path)"`],
    parameters: {
      [ARGS.model]: { verb: 'get', localName: 'input.rvt', description: 'The Revit model to check', required: true },
      [ARGS.rules]: { verb: 'get', localName: 'rules.json', description: 'The rule set (Model Health Checker format)', required: true },
      [ARGS.result]: { verb: 'put', localName: 'scan-result.json', description: 'The scan result (scan-result.schema.json)', required: true },
    },
    description: 'Runs the Model Health Checker engine on a Revit model; reads only',
  };
}

/** Fully qualified id for work items: "<nickname>.HealthCheck+prod". */
export const healthCheckId = (nickname: string) => `${nickname}.${ACTIVITY_ID}+${ALIAS}`;
