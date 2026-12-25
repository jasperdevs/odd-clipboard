/** What can be typed in a terminal. "what" is a short name for it, "says" one sentence about what it does. */
export type Command = { what: string; says: string; command: string };

/**
 * The part "From the command line" of the home page. It is not there while this is empty. An example:
 *   { what: "Find a copy", says: "Lists the copies with these words.", command: "oddclipboard find invoice" },
 */
export const commands: Command[] = [];
