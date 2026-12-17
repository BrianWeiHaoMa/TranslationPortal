'use strict';

// Shared parser and validator for Outgoing and Incoming numeric settings drafts.
// Accepts '.' and unambiguous decimal ',' while rejecting 3-fractional-digit comma
// groupings (such as "1,000" or "0,400") and malformed separators across validation,
// stepping, and save reconciliation.

const dotNumberPattern = /^(-?)(?:(\d+)(?:\.(\d+))?|\.(\d+))(?:[eE]([+-]?\d+))?$/;
const commaNumberPattern = /^(-?)(\d+),(\d+)$/;

function makeDecimal(negative, integerDigits, fractionDigits, exponent) {
  const digits = (integerDigits + fractionDigits).replace(/^0+/, '');
  let exp = exponent - fractionDigits.length;
  if (!digits) {
    return { negative: false, coeff: 0n, exp: 0 };
  }
  const trimmed = digits.replace(/0+$/, '');
  exp += digits.length - trimmed.length;
  return { negative, coeff: BigInt(trimmed), exp };
}

function compareDecimals(a, b) {
  if (a.coeff === 0n && b.coeff === 0n) return 0;
  if (a.coeff === 0n) return b.negative ? 1 : -1;
  if (b.coeff === 0n) return a.negative ? -1 : 1;
  if (a.negative !== b.negative) return a.negative ? -1 : 1;
  const sign = a.negative ? -1 : 1;
  const aDigits = a.coeff.toString();
  const bDigits = b.coeff.toString();
  const aOrder = aDigits.length + a.exp;
  const bOrder = bDigits.length + b.exp;
  if (aOrder !== bOrder) return (aOrder < bOrder ? -1 : 1) * sign;
  const maxLen = Math.max(aDigits.length, bDigits.length);
  const aPad = aDigits.padEnd(maxLen, '0');
  const bPad = bDigits.padEnd(maxLen, '0');
  if (aPad === bPad) return 0;
  return (aPad < bPad ? -1 : 1) * sign;
}

function isMultipleOfStep(value, min, step) {
  if (step.coeff === 0n) return true;
  if (value.coeff === 0n && min.coeff === 0n) return true;
  const minExp = Math.min(value.exp, min.exp, step.exp);
  const maxExp = Math.max(value.exp, min.exp, step.exp);
  if (maxExp - minExp > 100) {
    return value.exp >= step.exp && min.exp >= step.exp && step.coeff === 1n;
  }
  const scale = (dec) => {
    const mag = dec.coeff * (10n ** BigInt(dec.exp - minExp));
    return dec.negative ? -mag : mag;
  };
  return ((scale(value) - scale(min)) % scale(step)) === 0n;
}

function parseExactDecimal(text) {
  const match = dotNumberPattern.exec(text);
  if (!match) return null;
  const negative = match[1] === '-';
  const integerDigits = match[2] ?? '';
  const fractionDigits = match[3] ?? match[4] ?? '';
  const exponent = match[5] ? Number(match[5]) : 0;
  if (!Number.isSafeInteger(exponent)) return null;
  return makeDecimal(negative, integerDigits, fractionDigits, exponent);
}

// Parses a raw numeric draft into { value, decimal }, or null when empty, malformed,
// non-finite, or an ambiguous 3-fractional-digit comma grouping (e.g. "1,000").
function parseNumericDraft(raw) {
  if (typeof raw !== 'string') return null;
  const text = raw.trim();
  if (!text) return null;

  let normalized = text;
  if (text.includes(',')) {
    const commaMatch = commaNumberPattern.exec(text);
    if (!commaMatch || commaMatch[3].length === 3) {
      return null;
    }
    normalized = `${commaMatch[1]}${commaMatch[2]}.${commaMatch[3]}`;
  } else if (!dotNumberPattern.test(text)) {
    return null;
  }

  const decimal = parseExactDecimal(normalized);
  if (!decimal) return null;
  const value = Number(normalized);
  if (!Number.isFinite(value)) return null;
  return { value: value === 0 ? 0 : value, decimal };
}

// Validates an input element's draft against its min, max, and optional step grid.
// Returns { value: number | null, stepMismatch: boolean }.
function validateNumericDraft(input) {
  const parsed = parseNumericDraft(input.value);
  if (!parsed) {
    return { value: null, stepMismatch: false };
  }
  const min = parseExactDecimal(input.min);
  const max = parseExactDecimal(input.max);
  if (!min || !max) {
    return { value: null, stepMismatch: false };
  }
  const inRange = compareDecimals(parsed.decimal, min) >= 0 && compareDecimals(parsed.decimal, max) <= 0;
  const hasStep = Boolean(input.step) && input.step !== 'any';
  const step = hasStep ? parseExactDecimal(input.step) : null;
  const stepMismatch = Boolean(step) && !isMultipleOfStep(parsed.decimal, min, step);
  if (!inRange || stepMismatch) {
    return { value: null, stepMismatch };
  }
  return { value: parsed.value, stepMismatch: false };
}

// Computes the adjacent multiple of stepDelta in `direction` (+1 or -1) from an exact decimal,
// clamped to [minText, maxText], without floating-point tolerance skipping a grid stop.
function nextGridStep(baseDecimal, stepDelta, direction, minText, maxText) {
  const minVal = Number(minText);
  const maxVal = Number(maxText);
  const minDec = parseExactDecimal(minText);
  const maxDec = parseExactDecimal(maxText);
  const stepDec = parseExactDecimal(String(stepDelta));
  if (!baseDecimal || !minDec || !maxDec || !stepDec || stepDec.coeff === 0n) {
    return direction > 0 ? maxVal : minVal;
  }
  if (direction < 0 && compareDecimals(baseDecimal, minDec) <= 0) return minVal;
  if (direction > 0 && compareDecimals(baseDecimal, maxDec) >= 0) return maxVal;
  const minExp = Math.min(baseDecimal.exp, stepDec.exp);
  const maxExp = Math.max(baseDecimal.exp, stepDec.exp);
  if (maxExp - minExp > 100) {
    if (compareDecimals(baseDecimal, minDec) < 0) return minVal;
    if (compareDecimals(baseDecimal, maxDec) > 0) return maxVal;
    const steps = Number(baseDecimal.negative ? -baseDecimal.coeff : baseDecimal.coeff) * (10 ** baseDecimal.exp) / stepDelta;
    const fallbackSteps = direction > 0 ? Math.floor(steps) + 1 : Math.ceil(steps) - 1;
    return Math.min(maxVal, Math.max(minVal, Math.round(fallbackSteps * stepDelta * 1000) / 1000));
  }
  const num = (baseDecimal.negative ? -1n : 1n) * baseDecimal.coeff * (10n ** BigInt(baseDecimal.exp - minExp));
  const den = stepDec.coeff * (10n ** BigInt(stepDec.exp - minExp));
  let q = num / den;
  let r = num % den;
  if (r < 0n) {
    q -= 1n;
    r += den;
  }
  const nextSteps = direction > 0 ? q + 1n : (r === 0n ? q - 1n : q);
  const next = Math.round(Number(nextSteps) * stepDelta * 1000) / 1000;
  return Math.min(maxVal, Math.max(minVal, next));
}
