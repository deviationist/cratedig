import {
  lastPhrase,
  phraseForKey,
  placeholderFor,
  rememberPhrase,
} from './lastPhrase';

const memoryStorage = () => {
  const items = new Map();
  return {
    getItem: (key) => (items.has(key) ? items.get(key) : null),
    setItem: (key, value) => items.set(key, String(value)),
  };
};

describe('rememberPhrase and lastPhrase', () => {
  it('gives back the phrase last remembered', () => {
    const storage = memoryStorage();

    rememberPhrase('chris stussy', storage);
    rememberPhrase('chris stussy desire', storage);

    expect(lastPhrase(storage)).toBe('chris stussy desire');
  });

  it('keeps the last phrase when an empty one comes along', () => {
    const storage = memoryStorage();

    rememberPhrase('chris stussy', storage);
    rememberPhrase('', storage);

    expect(lastPhrase(storage)).toBe('chris stussy');
  });

  it('offers nothing when storage refuses', () => {
    const refusing = {
      getItem: () => {
        throw new Error('denied');
      },
      setItem: () => {
        throw new Error('denied');
      },
    };

    expect(() => rememberPhrase('chris stussy', refusing)).not.toThrow();
    expect(lastPhrase(refusing)).toBe('');
  });
});

describe('phraseForKey', () => {
  const tab = { enabled: true, key: 'Tab', phrase: 'chris stussy', value: '' };

  it('puts the phrase back on Tab in an empty box', () => {
    expect(phraseForKey(tab)).toBe('chris stussy');
  });

  it.each([
    ['something is typed', { value: 'chris' }],
    ['Shift is held', { shiftKey: true }],
    ['Ctrl is held', { ctrlKey: true }],
    ['Alt is held', { altKey: true }],
    ['Cmd is held', { metaKey: true }],
    ['it is another key', { key: 'ArrowRight' }],
    ['nothing was searched yet', { phrase: '' }],
    ['the option is off', { enabled: false }],
  ])('leaves Tab alone when %s', (_, change) => {
    expect(phraseForKey({ ...tab, ...change })).toBeUndefined();
  });
});

describe('placeholderFor', () => {
  const shown = {
    enabled: true,
    fallback: 'Search phrase',
    hasTab: true,
    phrase: 'chris stussy',
  };

  it('shows the last phrase and the key', () => {
    expect(placeholderFor(shown)).toBe('chris stussy  ·  Tab to reuse');
  });

  it.each([
    ['the option is off', { enabled: false }],
    ['there is no Tab key', { hasTab: false }],
    ['nothing was searched yet', { phrase: '' }],
  ])('keeps the plain prompt when %s', (_, change) => {
    expect(placeholderFor({ ...shown, ...change })).toBe('Search phrase');
  });
});
