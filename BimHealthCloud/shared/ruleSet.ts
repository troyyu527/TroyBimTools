/**
 * Checks a rule file before it is stored: a port of the Model Health Checker engine's RuleSetParser
 * (schema 1), with the same rules and the same messages. The engine skips a bad rule and scans with the
 * rest; an upload is stricter: any rule the engine would skip, or a file it can't read, refuses the file.
 * The cloud scan still runs the engine's own parser, so its result lists anything this port misses.
 */

export const RULE_SCHEMA_VERSION = 1;
/** Largest rule file the server accepts. */
export const MAX_RULE_FILE_KB = 512;

const RULE_FIELDS = new Set(['id', 'category', 'parameter', 'target', 'check', 'severity', 'message', 'comment']);
const TARGETS = ['instance', 'type', 'instanceOrType'];
const SEVERITIES = ['critical', 'warning', 'info'];
const CHECK_KINDS = ['required', 'regex', 'allowedValues', 'numericRange'];
/** UnitConversion.KnownUnits without "" (a plain number). */
const UNITS = ['cm', 'ft', 'ft2', 'ft3', 'in', 'm', 'm2', 'm3', 'mm'];

export interface RuleSetCheck {
  /** The engine would load every rule: the file can be stored. */
  ok: boolean;
  name: string;
  version: string;
  /** Rules the engine would load. */
  ruleIds: string[];
  /** The engine's messages, in its order; on an ok file only notes (an unknown field ignored, …). */
  problems: string[];
}

type Json = null | boolean | number | string | Json[] | { [key: string]: Json };
type JsonObject = { [key: string]: Json };

const isObject = (v: Json | undefined): v is JsonObject => typeof v === 'object' && v !== null && !Array.isArray(v);
const str = (o: JsonObject, field: string) => (typeof o[field] === 'string' ? (o[field] as string) : null);
const blank = (s: string | null) => s === null || s.trim() === '';

export function checkRuleSet(text: string): RuleSetCheck {
  const refused = (problem: string): RuleSetCheck => ({ ok: false, name: '(none)', version: '0', ruleIds: [], problems: [problem] });

  let root: Json;
  try {
    root = JSON.parse(withoutCommentsAndTrailingCommas(text)) as Json;
  } catch (error) {
    return refused(`Not valid JSON: ${(error as Error).message}`);
  }
  if (!isObject(root)) {
    return refused('The file must contain one JSON object.');
  }
  const schema = Number.isInteger(root.schemaVersion) ? (root.schemaVersion as number) : 0;
  if (schema !== RULE_SCHEMA_VERSION) {
    return refused(`schemaVersion must be ${RULE_SCHEMA_VERSION} (found ${schema === 0 ? 'none' : schema}).`);
  }

  const problems: string[] = [];
  let ok = true;

  const categories = root.duplicateMarkCategories;
  if (categories !== undefined) {
    if (!Array.isArray(categories)) {
      problems.push('duplicateMarkCategories must be a list of category names.');
      ok = false;
    } else {
      for (const item of categories) {
        if (!(typeof item === 'string' && isCategoryName(item))) {
          problems.push(`duplicateMarkCategories: "${typeof item === 'string' ? item : JSON.stringify(item)}" is not a category name like "OST_Doors".`);
          ok = false;
        }
      }
    }
  }

  const ruleIds: string[] = [];
  const rules = root.rules;
  if (!Array.isArray(rules)) {
    problems.push('The file has no "rules" list.');
    ok = false;
  } else {
    const seen = new Set<string>();
    rules.forEach((item, n) => {
      const errors: string[] = [];
      let loaded = false;
      let id: string | null = null;
      if (isObject(item)) {
        id = str(item, 'id');
        loaded = checkRule(item, errors);
        if (loaded && seen.has(id!.toLowerCase())) {
          errors.push(`the id "${id}" is used by an earlier rule`);
          loaded = false;
        }
      } else {
        errors.push('must be a JSON object');
      }
      if (errors.length > 0) {
        problems.push(`${id === null ? `Rule #${n + 1}` : `Rule ${id}`} ${loaded ? 'loaded' : 'skipped'}: ${errors.join('; ')}.`);
      }
      if (loaded) {
        seen.add(id!.toLowerCase());
        ruleIds.push(id!);
      } else {
        ok = false;
      }
    });
  }

  return { ok, name: str(root, 'name') ?? '(unnamed rule set)', version: str(root, 'version') ?? '0', ruleIds, problems };
}

/** One rule: every message goes to errors; true when the engine would load it (only unknown fields noted). */
function checkRule(item: JsonObject, errors: string[]): boolean {
  const fatal: string[] = [];
  for (const field of Object.keys(item)) {
    if (!RULE_FIELDS.has(field)) {
      errors.push(`unknown field "${field}" ignored`);
    }
  }
  if (blank(str(item, 'id'))) fatal.push('"id" is missing');
  if (!isCategoryName(str(item, 'category'))) fatal.push('"category" must be a category name like "OST_Walls"');
  checkParameter(item, fatal);
  checkEnum(item, 'target', TARGETS, true, fatal);
  checkEnum(item, 'severity', SEVERITIES, false, fatal);
  if (blank(str(item, 'message'))) fatal.push('"message" is missing');
  checkCheck(item, fatal);
  errors.push(...fatal);
  return fatal.length === 0;
}

function checkParameter(item: JsonObject, fatal: string[]): void {
  const p = item.parameter;
  if (!isObject(p)) {
    fatal.push('"parameter" must be an object with builtIn, shared or name');
    return;
  }
  const shared = str(p, 'shared');
  if (shared !== null && !isGuid(shared)) {
    fatal.push(`parameter.shared "${shared}" is not a GUID`);
    return;
  }
  if (blank(str(p, 'builtIn')) && shared === null && blank(str(p, 'name'))) {
    fatal.push('"parameter" needs builtIn, shared or name');
  }
}

function checkCheck(item: JsonObject, fatal: string[]): void {
  const c = item.check;
  if (!isObject(c)) {
    fatal.push('"check" must be an object with a kind');
    return;
  }
  const kind = checkEnum(c, 'kind', CHECK_KINDS, false, fatal);
  switch (kind) {
    case 'regex': {
      // .NET and JavaScript regex differ, so the pattern itself is left to the engine (its result lists a bad one)
      if (!str(c, 'pattern')) {
        fatal.push('a regex check needs a "pattern"');
      }
      break;
    }
    case 'allowedValues': {
      const values = c.values;
      if (!Array.isArray(values) || values.length === 0 || values.some((v) => typeof v !== 'string')) {
        fatal.push('an allowedValues check needs "values": a non-empty list of strings');
      }
      break;
    }
    case 'numericRange': {
      const min = optionalNumber(c, 'min', fatal);
      const max = optionalNumber(c, 'max', fatal);
      const unit = str(c, 'unit') ?? '';
      if (min === null && max === null) {
        fatal.push('a numericRange check needs "min", "max" or both');
      } else if (min !== null && max !== null && min > max) {
        fatal.push(`min (${min}) is greater than max (${max})`);
      } else if (unit !== '' && !UNITS.includes(unit.toLowerCase())) {
        fatal.push(`unknown unit "${unit}" (known: ${UNITS.join(', ')}, or none)`);
      }
      break;
    }
  }
}

/** Enum.TryParse(ignoreCase) and not a number; returns the canonical name, or null with a message. */
function checkEnum(o: JsonObject, field: string, names: string[], optional: boolean, fatal: string[]): string | null {
  const text = str(o, field);
  if (text === null) {
    if (!optional) fatal.push(`"${field}" is missing (${names.join(', ')})`);
    return null;
  }
  const name = names.find((n) => n.toLowerCase() === text.trim().toLowerCase());
  if (name) return name;
  fatal.push(`"${field}" "${text}" is not one of ${names.join(', ')}`);
  return null;
}

function optionalNumber(o: JsonObject, field: string, fatal: string[]): number | null {
  const value = o[field];
  if (value === undefined || value === null) return null;
  if (typeof value === 'number') return value;
  fatal.push(`"${field}" must be a number, not ${JSON.stringify(value)}`);
  return null;
}

const isCategoryName = (text: string | null) => text !== null && text.length > 4 && text.startsWith('OST_') && !text.includes(' ');

const GUID_D = '[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}';
/** Guid.TryParse's common forms: N (32 digits), D (dashes), B {…} and P (…). */
const GUID = new RegExp(String.raw`^(?:[0-9a-f]{32}|${GUID_D}|\{${GUID_D}\}|\(${GUID_D}\))$`, 'i');
const isGuid = (text: string) => GUID.test(text.trim());

/**
 * The engine reads JSON with comments and trailing commas (JsonCommentHandling.Skip, AllowTrailingCommas):
 * strips both outside strings, so JSON.parse reads the same files.
 */
export function withoutCommentsAndTrailingCommas(text: string): string {
  return scan(scan(text, true), false);
}

const CLOSER = /\s*[}\]]/y;
/** Only whitespace, then } or ], from position i on. */
function closesNext(text: string, i: number): boolean {
  CLOSER.lastIndex = i;
  return CLOSER.test(text);
}

/** Copies text, keeping strings as they are; outside them drops comments (first pass) or trailing commas. */
function scan(text: string, comments: boolean): string {
  let out = '';
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (ch === '"') {
      let j = i + 1;
      while (j < text.length && text[j] !== '"') j += text[j] === '\\' ? 2 : 1;
      out += text.slice(i, j + 1);
      i = j;
    } else if (comments && ch === '/' && text[i + 1] === '/') {
      while (i < text.length && text[i] !== '\n') i++;
      out += '\n';
    } else if (comments && ch === '/' && text[i + 1] === '*') {
      const end = text.indexOf('*/', i + 2);
      i = end < 0 ? text.length : end + 1;
      out += ' ';
    } else if (!comments && ch === ',' && closesNext(text, i + 1)) {
      // a trailing comma: dropped
    } else {
      out += ch;
    }
  }
  return out;
}
