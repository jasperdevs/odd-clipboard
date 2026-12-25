/** What can be typed in a terminal, from simple to clever. "what" says in a few words what the line does. */
export type Command = { what: string; line: string };

/** The part "In the terminal too" of the home page. It is not there while this is empty. */
export const commands: Command[] = [
  { what: "Find a copy, even with a typing mistake", line: "oddclipboard search berlin adress" },
  { what: "Save the picture you copied last", line: "oddclipboard get newest -o picture.png" },
  { what: "Keep what another command says, and put it on the clipboard", line: "git log -1 | oddclipboard add --copy" },
  { what: "Tidy the JSON you copied, and copy it again", line: "oddclipboard copy newest --change json" },
  { what: "All your links as JSON, for a script", line: "oddclipboard list 1000 --kind link --json" },
];
