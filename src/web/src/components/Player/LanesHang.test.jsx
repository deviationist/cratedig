import { lanesHeight } from './Parts';
import { readFileSync } from 'node:fs';
import path from 'node:path';

// in the wide bar the problem lanes hang below the waveform, in room the bar
// makes for them, so the row stays centred on the waveform alone. The room is
// computed in JS from the numbers the CSS draws the lanes with: the two must
// agree, or the lanes overlap the bar's edge or leave a gap under it

const css = readFileSync(path.join(__dirname, 'Player.css'), 'utf8');

const rule = (selector) => {
  const start = css.indexOf(`\n${selector} {`);
  return css.slice(start, css.indexOf('}', start));
};

const px = (block, property) =>
  Number(new RegExp(`\\n\\s*${property}:\\s*(\\d+)px`, 'u').exec(block)[1]);

describe('the lanes hung below the waveform', () => {
  it('makes no room when there are none', () => {
    expect(lanesHeight(0)).toBe(0);
  });

  it('makes as much room as the CSS draws them in', () => {
    const lanes = rule('.player-lanes');
    const lane = rule('.player-lane');
    const above = px(lanes, 'margin-top');
    const gap = px(lanes, 'gap');
    const height = px(lane, 'height');

    for (const count of [1, 2, 3]) {
      expect(lanesHeight(count)).toBe(
        above + height * count + gap * (count - 1),
      );
    }
  });

  it('hangs them in the wide bar only, with the bar growing to fit', () => {
    expect(rule('.player-wide .player-lanes')).toMatch(/position: absolute/u);
    expect(css).toMatch(
      /\.player-wide \{\n\s*padding-bottom: calc\(14px \+ var\(--player-hang, 0px\)\);/u,
    );
  });
});
