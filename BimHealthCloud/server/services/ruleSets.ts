/**
 * The rule sets a scan can use: "Default" (the Model Health Checker's own file, read when used, so an edit
 * applies at the next scan) and the files users upload, checked by the engine's rules first (shared/ruleSet.ts).
 */
import { readFileSync } from 'node:fs';
import type { RuleSetAnswer, RuleSetInfo } from '../../shared/api.ts';
import { checkRuleSet, MAX_RULE_FILE_KB } from '../../shared/ruleSet.ts';
import type { Store } from './store.ts';

export const DEFAULT_RULE_SET = 'Default';

export type AddResult = { ok: true; answer: RuleSetAnswer } | { ok: false; error: string; problems: string[] };

export interface RuleSets {
  /** Default first, then the uploaded ones by name. */
  list(): RuleSetInfo[];
  /** The stored spelling of a rule set's name (any case), or null when there is none. */
  resolve(name: string): string | null;
  /** The rules.json text Design Automation gets, or null for an unknown name. */
  content(name: string): string | null;
  /** Checks an uploaded file and stores it; refuses it with the engine's messages when a rule would be skipped. */
  add(fileName: string, text: string, now: string): AddResult;
}

export function createRuleSets(store: Store, defaultFile: string): RuleSets {
  const isDefault = (name: string) => name.toLowerCase() === DEFAULT_RULE_SET.toLowerCase();
  const defaultText = () => readFileSync(defaultFile, 'utf8');

  const sets: RuleSets = {
    list() {
      const checked = checkRuleSet(defaultText());
      return [
        { name: DEFAULT_RULE_SET, version: checked.version, ruleCount: checked.ruleIds.length, builtIn: true, uploadedAt: null },
        ...store.ruleSets(),
      ];
    },

    resolve(name) {
      const wanted = name.trim().toLowerCase();
      return isDefault(wanted) ? DEFAULT_RULE_SET : store.ruleSets().find((r) => r.name.toLowerCase() === wanted)?.name ?? null;
    },

    content: (name) => (isDefault(name) ? defaultText() : store.ruleSetContent(name)),

    add(fileName, text, now) {
      if (Buffer.byteLength(text) > MAX_RULE_FILE_KB * 1024) {
        return { ok: false, error: `A rule file can be up to ${MAX_RULE_FILE_KB} KB.`, problems: [] };
      }
      const checked = checkRuleSet(text);
      if (!checked.ok) {
        const n = checked.problems.length;
        return { ok: false, error: `The rule file has ${n} problem${n === 1 ? '' : 's'}; nothing was stored.`, problems: checked.problems };
      }
      if (checked.ruleIds.length === 0) {
        return { ok: false, error: 'The rule file has no rules.', problems: [] };
      }
      const named = checked.name !== '(unnamed rule set)' ? checked.name : fileName.replace(/\.json$/i, '');
      const name = named.trim().slice(0, 100);
      if (name === '') {
        return { ok: false, error: 'Give the rule set a "name" in the file.', problems: [] };
      }
      if (isDefault(name)) {
        return { ok: false, error: `"${DEFAULT_RULE_SET}" is the built-in rule set; give your file another "name".`, problems: [] };
      }
      const { ruleSet, replaced } = store.saveRuleSet({ name, version: checked.version, ruleCount: checked.ruleIds.length, content: text }, now);
      return { ok: true, answer: { ruleSet, replaced, notes: checked.problems } };
    },
  };
  return sets;
}
