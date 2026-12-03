const nonEmpty = (value) =>
  typeof value === 'string' && value.trim() !== '' ? value : undefined;

/**
 * What the server said about a failed request, if it said anything.
 *
 * The body when it is text with something in it, or the `detail` or `title`
 * of an ASP.NET ProblemDetails object (what a model validation failure
 * answers with). Undefined when the response has no body, or one that is not
 * meant to be read by a person.
 * @param {*} error - What a request rejected with.
 * @returns {string|undefined} The server's explanation, if there is one.
 */
export const responseText = (error) => {
  const data = error?.response?.data;

  if (data && typeof data === 'object') {
    return nonEmpty(data.detail) ?? nonEmpty(data.title);
  }

  return nonEmpty(data);
};

/**
 * The most useful thing to tell someone about a failed request.
 *
 * `error?.response?.data ?? error?.message` reads as "the body, or else the
 * message", but `??` only moves on from null and undefined. A response with
 * an empty body has `data === ''`, so the toast said nothing at all; and a
 * ProblemDetails body is an object, not something to show.
 *
 * So: the server's own explanation, then the error's message (axios writes the
 * status there: "Request failed with status code 404"), then the error itself
 * if it is a string, then the fallback.
 * @param {*} error - What a request rejected with.
 * @param {string} [fallback] - What to say when nothing else has any text.
 * @returns {string} A message, never empty.
 */
export const errorMessage = (error, fallback = 'Something went wrong') =>
  responseText(error) ??
  nonEmpty(error?.message) ??
  nonEmpty(error) ??
  fallback;
