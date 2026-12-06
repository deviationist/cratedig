const overrides = {
  eqeqeq: ['error', 'always', { null: 'ignore' }], // noisy
  'id-length': 'off', // noisy
  'no-console': 'off', // noisy
  'no-eq-null': 'off', // noisy
  'no-negated-condition': 'off', // noisy
  'react/forbid-component-props': 'off', // noisy
  'react/prop-types': 'off', // noisy
  'canonical/sort-keys': 'off', // noisy
  'unicorn/no-array-reduce': 'off', // noisy
  'unicorn/prevent-abbreviations': 'off',
  // every toast goes through lib/toast, which sends it to the Mac's
  // Notification Center while the app's window is not in focus
  'no-restricted-imports': [
    'error',
    {
      paths: [
        {
          importNames: ['toast'],
          message: "Import toast from lib/toast, not from 'react-toastify'.",
          name: 'react-toastify',
        },
      ],
    },
  ],
};

/** @type {import('eslint').Linter.Config} */
module.exports = {
  extends: ['canonical/auto', 'canonical/browser', 'canonical/node'],
  ignorePatterns: ['build', 'node_modules', 'package-lock.json'],
  overrides: [
    {
      extends: [
        'canonical',
        'canonical/regexp',
        'canonical/jsdoc',
        'canonical/jsx-a11y',
        'canonical/react',
        'canonical/prettier',
      ],
      files: ['*.jsx'],
      parserOptions: {
        babelOptions: {
          parserOpts: {
            plugins: ['jsx'],
          },
        },
      },
      rules: {
        ...overrides,
        'react/no-set-state': 'off', // only useful when using state libs
      },
    },
    {
      extends: ['canonical/jest'],
      files: '*.test.{js,jsx}',
    },
    {
      // the one place react-toastify's toast is called, and the tests that
      // mock it
      files: ['src/lib/toast.js', '*.test.{js,jsx}'],
      rules: {
        'no-restricted-imports': 'off',
      },
    },
  ],
  root: true,
  rules: {
    ...overrides,

    'import/no-unassigned-import': [
      'error',
      {
        allow: ['semantic-ui-less/semantic.less', '**/*.css'],
      },
    ],
  },
};
