// Vite lowers syntax, but both entry points and their dependencies also use newer built-ins.
import 'core-js/actual/array/at';
import 'core-js/actual/array/find-last';
import 'core-js/actual/array/find-last-index';
import 'core-js/actual/array/to-reversed';
import 'core-js/actual/array/to-sorted';
import 'core-js/actual/object/has-own';
import 'core-js/actual/string/at';

// Animate UI uses completion promises and individual translate keyframes.
export const supportsControlAnimations =
  typeof Animation !== 'undefined' &&
  'finished' in Animation.prototype &&
  CSS.supports('translate', '1px');
