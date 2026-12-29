package org.libsdl.app;

import org.junit.Test;

import static org.junit.Assert.assertEquals;

public class SDLTextDeletionTest {
    /** Backspaces the game receives: diff backspaces plus compensation. */
    private static int gameBackspaces(String committed, String afterDelete,
                                      int requestedBefore, int deletedUnits,
                                      boolean composing) {
        int emitted = SDLTextDeletion.backspacesForDiff(committed, afterDelete);
        return emitted + SDLTextDeletion.missingBackspaces(
                requestedBefore, emitted, deletedUnits, composing);
    }

    @Test
    public void emptyEditorStillDeletesFromGameField() {
        // Keyboard reopened over a field that already has text.
        assertEquals(1, gameBackspaces("", "", 1, 0, false));
        assertEquals(3, gameBackspaces("", "", 3, 0, false));
    }

    @Test
    public void editorShorterThanRequestDeletesTheRemainder() {
        // Dummy editor held two characters, IME asked to delete five.
        assertEquals(5, gameBackspaces("ab", "", 5, 2, false));
    }

    @Test
    public void cursorAtEditorStartDeletesFromGameField() {
        // Nothing before the dummy cursor, so the editor text is unchanged.
        assertEquals(1, gameBackspaces("ab", "ab", 1, 0, false));
    }

    @Test
    public void composingDeletionSendsNoCompensation() {
        // Deleting composing text only forwards the diff for that text.
        assertEquals(1, gameBackspaces("ni", "n", 1, 1, true));
        assertEquals(2, gameBackspaces("ni", "", 5, 2, true));
        assertEquals(0, gameBackspaces("", "", 1, 0, true));
    }

    @Test
    public void normalDeletionIsNotDuplicated() {
        assertEquals(1, gameBackspaces("abc", "ab", 1, 1, false));
        assertEquals(3, gameBackspaces("abc", "", 3, 3, false));
        assertEquals(0, gameBackspaces("abc", "abc", 0, 0, false));
    }

    @Test
    public void supplementaryCharactersCountOnce() {
        String emoji = new String(Character.toChars(0x1F600));
        // Char API: deleting the emoji requests two units, one game deletion.
        assertEquals(1, gameBackspaces("a" + emoji, "a", 2, 2, false));
        // Code point API: two requested, editor held one, one more is owed.
        assertEquals(2, gameBackspaces(emoji, "", 2, 1, false));
    }
}
