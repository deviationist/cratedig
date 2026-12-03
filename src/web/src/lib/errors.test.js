import { errorMessage, responseText } from './errors';

// the shape axios rejects with when the server answered
const rejected = ({ data, status = 500 }) => ({
  message: `Request failed with status code ${status}`,
  response: { data, status },
});

describe('responseText', () => {
  it('returns a text body', () => {
    expect(responseText(rejected({ data: 'User is offline' }))).toBe(
      'User is offline',
    );
  });

  it('returns nothing for an empty or blank body', () => {
    expect(responseText(rejected({ data: '' }))).toBeUndefined();
    expect(responseText(rejected({ data: '  \n' }))).toBeUndefined();
  });

  it('reads the detail, then the title, of a ProblemDetails body', () => {
    expect(
      responseText(
        rejected({
          data: { detail: 'Id is not a GUID', title: 'Bad Request' },
        }),
      ),
    ).toBe('Id is not a GUID');
    expect(
      responseText(
        rejected({
          data: { title: 'One or more validation errors occurred.' },
        }),
      ),
    ).toBe('One or more validation errors occurred.');
  });

  it('returns nothing when there was no response', () => {
    expect(responseText(new Error('Network Error'))).toBeUndefined();
    expect(responseText(undefined)).toBeUndefined();
  });
});

describe('errorMessage', () => {
  it('prefers what the server said', () => {
    expect(
      errorMessage(rejected({ data: 'User is offline', status: 404 })),
    ).toBe('User is offline');
  });

  it('falls back to the status when the body is empty', () => {
    expect(errorMessage(rejected({ data: '', status: 404 }))).toBe(
      'Request failed with status code 404',
    );
  });

  it('does not show a body that is not text', () => {
    expect(errorMessage(rejected({ data: { status: 400 }, status: 400 }))).toBe(
      'Request failed with status code 400',
    );
  });

  it('uses the message of an error that never reached the server', () => {
    expect(errorMessage(new Error('Network Error'))).toBe('Network Error');
  });

  it('uses a thrown string as it is', () => {
    expect(errorMessage('Search not found')).toBe('Search not found');
  });

  it('says something even when nothing has any text', () => {
    expect(errorMessage(undefined)).toBe('Something went wrong');
    expect(errorMessage({}, 'Failed to cancel the scan')).toBe(
      'Failed to cancel the scan',
    );
  });
});
