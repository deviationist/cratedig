import fs from 'node:fs';
import path from 'node:path';

const read = (...file) =>
  fs.readFileSync(path.join(__dirname, ...file), 'utf8');

describe('Conversion.css', () => {
  // a colour the dark theme does not define takes its fallback, light mode's
  // own, in dark mode too
  it('takes its colours from ones the dark theme defines', () => {
    const theme = read('..', 'App.css');
    const used = read('Conversion.css').match(/var\(--(?:slskd|smui)-[\w-]+/gu);
    const names = [...new Set(used.map((use) => use.slice('var('.length)))];

    expect(names.length).toBeGreaterThan(0);
    expect(names.filter((name) => !theme.includes(`${name}:`))).toEqual([]);
  });
});
