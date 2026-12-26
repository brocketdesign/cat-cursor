# Translate Cat Cursor

Every language is one file in this folder. The Mac and Windows apps use the same files, and they only hold text.

## Make a language

1. In the app, click the speech bubble at the top of the window and choose **Create a language…**. (Or copy [`en.json`](en.json) from here.)
2. Fill in the top of the file: the language's own name (`Deutsch`, not `German`), its short code (`de`, `pt-BR`, `zh-Hant`) and your name if you like.
3. Translate the text on the right of each line. Leave the part on the left alone.

   ```json
   "tab.style": "Stil",
   "delete.ask": "„{name}“ löschen?"
   ```

4. Back in the app, click the speech bubble and choose **Add a language…**. To see later changes, add the file again.

You can also give the file to an AI such as Claude and ask it to translate the right side. Read the result in the app before you share it.

## Good to know

- Keep the words in `{curly brackets}`. The app puts a name or a number there. A line that loses one is shown in English.
- Lines you leave out are shown in English, so half a translation already works.
- `word.…` is what the characters shout. Use the sound that animal makes in your language, in 10 characters or less.
- `surprise.names` is a list of pet names with commas in between. Pick your own.
- Keep the labels under `edit.` short, because there isn't much room.
- `menu.off.mac` or `cursor.login.windows` is only for that system. You only need such a line if the words should differ there.
- Languages written from right to left show up, but the window isn't mirrored for them yet.

## Share it

Open a pull request that adds your file here, named after its code, such as `de.json`. Or [open an issue](https://github.com/brocketdesign/cat-cursor/issues/new) and drop the file in. `python3 Languages/check.py` finds mistakes, and GitHub runs it for you.

简体中文 is based on the translation by [ed20000](https://github.com/ed20000).
