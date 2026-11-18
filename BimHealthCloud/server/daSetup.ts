/**
 * `npm run da:setup`: registers this app with Design Automation once, and again after each `npm run bundle`:
 * the nickname, the HealthBundle app bundle and the HealthCheck activity, both under the alias "prod".
 * These calls are not rated (no usage); only work items are.
 */
import { existsSync } from 'node:fs';
import { loadConfig, readEnvFile } from './config.ts';
import { createApsAuth, sdkTokenRequest } from './services/apsAuth.ts';
import { createDesignAutomation, DaError } from './services/designAutomation.ts';
import { ALIAS, BUNDLE_ID, BUNDLE_ZIP, ENGINE, healthCheckActivity } from './services/healthActivity.ts';

readEnvFile();
const { aps } = loadConfig();
if (!aps) {
  throw new Error('APS not configured: fill in .env first (see .env.example).');
}
if (!existsSync(BUNDLE_ZIP)) {
  throw new Error(`${BUNDLE_ZIP} not found: run "npm run bundle" first.`);
}

const da = createDesignAutomation(createApsAuth(sdkTokenRequest(aps)));

if ((await da.nickname()) !== aps.nickname) {
  try {
    await da.setNickname(aps.nickname);
  } catch (error) {
    if (error instanceof DaError && error.status === 409) {
      throw new Error(`The nickname "${aps.nickname}" is taken, or this app already has bundles under another nickname. Choose another DA_NICKNAME.`);
    }
    throw error;
  }
}
console.log(`Nickname: ${aps.nickname}`);

const bundle = await da.publishBundle(BUNDLE_ID, ENGINE, BUNDLE_ZIP, ALIAS);
console.log(`App bundle ${BUNDLE_ID} version ${bundle} → ${ALIAS}`);

const activity = healthCheckActivity(aps.nickname);
const version = await da.publishActivity(activity, ALIAS);
console.log(`Activity ${activity.id} version ${version} → ${ALIAS} (engine ${ENGINE})`);
