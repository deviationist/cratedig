import { shortVersion } from './AppFooter';

describe('shortVersion', () => {
  it('keeps the release and drops the build and its suffix', () => {
    expect(shortVersion('0.1.5.65534-local')).toBe('0.1.5');
    expect(shortVersion('0.1.5')).toBe('0.1.5');
  });

  it('shows a version of another shape as it is', () => {
    expect(shortVersion('canary')).toBe('canary');
    expect(shortVersion(undefined)).toBe('');
  });
});
