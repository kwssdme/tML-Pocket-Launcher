package org.libsdl.app;

/**
 * Pure arithmetic for turning an IME deletion request into game backspaces.
 *
 * The Android dummy editor only mirrors part of the focused game field: it is
 * empty after the keyboard reopens, and it never contains text the game field
 * already had. Deleting from the dummy editor therefore removes fewer
 * characters than the IME asked for, and the text diff alone would send too
 * few backspaces to the game, which looks like deletion stopping working.
 */
final class SDLTextDeletion {
    private SDLTextDeletion() {
    }

    /** Length in chars of the longest common prefix, compared by code point. */
    static int commonPrefixLength(String committed, String text) {
        int compareLength = Math.min(committed.length(), text.length());
        int matchLength = 0;
        while (matchLength < compareLength) {
            int codePoint = committed.codePointAt(matchLength);
            if (codePoint != text.codePointAt(matchLength)) {
                break;
            }
            matchLength += Character.charCount(codePoint);
        }
        return matchLength;
    }

    /** Backspaces the diff from committed to text sends to the game. */
    static int backspacesForDiff(String committed, String text) {
        int matchLength = commonPrefixLength(committed, text);
        return committed.codePointCount(matchLength, committed.length());
    }

    /**
     * Extra backspaces still owed after the diff, so the game receives as many
     * deletions as the IME requested before the cursor.
     *
     * deletedUnits is how much the dummy editor actually removed before its
     * cursor, in the units the IME requested (chars or code points). It caps
     * the compensation: deleting one supplementary character through the char
     * API requests two units but is a single game deletion, so the diff
     * backspace already covers it.
     *
     * While a composition is active the IME is editing its composing text,
     * which the diff already forwards; compensating then could delete real
     * game text the IME never asked to remove, so nothing extra is owed.
     */
    static int missingBackspaces(int requestedBefore, int emittedBackspaces,
                                 int deletedUnits, boolean composing) {
        if (composing || requestedBefore <= 0) {
            return 0;
        }
        int byEmitted = requestedBefore - Math.max(0, emittedBackspaces);
        int byDeleted = requestedBefore - Math.max(0, deletedUnits);
        return Math.max(0, Math.min(byEmitted, byDeleted));
    }
}
