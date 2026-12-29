package org.libsdl.app;

import android.content.*;
import android.os.Build;
import android.text.Editable;
import android.text.Selection;
import android.view.*;
import android.view.inputmethod.BaseInputConnection;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.TextAttribute;
import android.widget.EditText;

public class SDLInputConnection extends BaseInputConnection
{
    protected EditText mEditText;
    protected String mCommittedText = "";

    public SDLInputConnection(View targetView, boolean fullEditor) {
        super(targetView, fullEditor);
        mEditText = new EditText(SDL.getContext());
    }

    @Override
    public Editable getEditable() {
        return mEditText.getEditableText();
    }

    @Override
    public boolean sendKeyEvent(KeyEvent event) {
        /*
         * This used to handle the keycodes from soft keyboard (and IME-translated input from hardkeyboard)
         * However, as of Ice Cream Sandwich and later, almost all soft keyboard doesn't generate key presses
         * and so we need to generate them ourselves in commitText.  To avoid duplicates on the handful of keys
         * that still do, we empty this out.
         */

        /*
         * Return DOES still generate a key event, however.  So rather than using it as the 'click a button' key
         * as we do with physical keyboards, let's just use it to hide the keyboard.
         */

        if (event.getKeyCode() == KeyEvent.KEYCODE_ENTER) {
            if (SDLActivity.onNativeSoftReturnKey()) {
                clearText();
                return true;
            }
        }

        return super.sendKeyEvent(event);
    }

    @Override
    public boolean performEditorAction(int actionCode) {
        if (actionCode != EditorInfo.IME_ACTION_DONE || SDLActivity.mSingleton == null) {
            return super.performEditorAction(actionCode);
        }
        // Some keyboards send Done without an Enter key event. Finish the IME
        // composition before the game sees Enter and commits its current field.
        finishComposingText();
        updateText();
        SDLActivity.onNativeKeyDown(KeyEvent.KEYCODE_ENTER);
        SDLActivity.onNativeKeyUp(KeyEvent.KEYCODE_ENTER);
        SDLActivity.mSingleton.onGameEditorDone();
        clearText();
        return true;
    }

    public void clearText() {
        Editable content = getEditable();
        if (content != null) {
            content.clear();
        }
        mCommittedText = "";
    }

    @Override
    public boolean finishComposingText() {
        boolean result = super.finishComposingText();
        Editable content = getEditable();
        if (content != null && !mCommittedText.equals(content.toString())) {
            updateText();
        }
        return result;
    }

    @Override
    public boolean replaceText(int start, int end, CharSequence text, int newCursorPosition, TextAttribute textAttribute) {
        if (Build.VERSION.SDK_INT < 34) {
            return false;
        }
        if (!super.replaceText(start, end, text, newCursorPosition, textAttribute)) {
            return false;
        }
        updateText();
        return true;
    }

    @Override
    public boolean commitText(CharSequence text, int newCursorPosition) {
        if (!super.commitText(text, newCursorPosition)) {
            return false;
        }
        updateText();
        return true;
    }

    @Override
    public boolean setComposingText(CharSequence text, int newCursorPosition) {
        if (!super.setComposingText(text, newCursorPosition)) {
            return false;
        }
        updateText();
        return true;
    }

    @Override
    public boolean deleteSurroundingText(int beforeLength, int afterLength) {
        return deleteSurrounding(beforeLength, afterLength, false);
    }

    @Override
    public boolean deleteSurroundingTextInCodePoints(int beforeLength, int afterLength) {
        return deleteSurrounding(beforeLength, afterLength, true);
    }

    private boolean deleteSurrounding(int beforeLength, int afterLength, boolean inCodePoints) {
        Editable content = getEditable();
        if (content == null) {
            return false;
        }
        // Snapshot before deleting: removing the composing text removes its span.
        boolean composing = BaseInputConnection.getComposingSpanStart(content) != -1;
        String textBefore = content.toString();
        int selectionBefore = Selection.getSelectionStart(content);
        boolean deleted = inCodePoints
                ? super.deleteSurroundingTextInCodePoints(beforeLength, afterLength)
                : super.deleteSurroundingText(beforeLength, afterLength);
        int selectionAfter = Selection.getSelectionStart(content);
        int deletedUnits = 0;
        if (selectionAfter >= 0 && selectionAfter < selectionBefore
                && selectionBefore <= textBefore.length()) {
            String deletedSegment = textBefore.substring(selectionAfter, selectionBefore);
            deletedUnits = inCodePoints
                    ? deletedSegment.codePointCount(0, deletedSegment.length())
                    : deletedSegment.length();
        }
        int emitted = updateText();
        // The dummy editor can hold less text before the cursor than the game
        // field (empty after reopening, shorter than the field, cursor at its
        // start), so the diff may send fewer backspaces than requested. Send
        // the remainder so every requested deletion reaches the game.
        int missing = SDLTextDeletion.missingBackspaces(
                beforeLength, emitted, deletedUnits, composing);
        for (int i = 0; i < missing; i++) {
            nativeGenerateScancodeForUnichar('\b');
        }
        return deleted || missing > 0;
    }

    /** Forwards the dummy editor diff to the game; returns backspaces sent. */
    protected int updateText() {
        final Editable content = getEditable();
        if (content == null) {
            return 0;
        }

        String text = content.toString();
        int matchLength = SDLTextDeletion.commonPrefixLength(mCommittedText, text);
        int offset;

        /* Backspace over characters that are no longer in the string */
        /* FIXME: This doesn't handle graphemes, like '🌬️' */
        int emitted = SDLTextDeletion.backspacesForDiff(mCommittedText, text);
        for (int i = 0; i < emitted; i++) {
            nativeGenerateScancodeForUnichar('\b');
        }

        if (matchLength < text.length()) {
            String pendingText = text.subSequence(matchLength, text.length()).toString();
            if (!SDLActivity.dispatchingKeyEvent()) {
                for (offset = 0; offset < pendingText.length(); ) {
                    int codePoint = pendingText.codePointAt(offset);
                    if (codePoint == '\n') {
                        if (SDLActivity.onNativeSoftReturnKey()) {
                            clearText();
                            return emitted;
                        }
                    }
                    /* Higher code points don't generate simulated scancodes */
                    if (codePoint > 0 && codePoint < 128) {
                        nativeGenerateScancodeForUnichar((char)codePoint);
                    }
                    offset += Character.charCount(codePoint);
                }
            }
            SDLInputConnection.nativeCommitText(pendingText, 0);
        }
        mCommittedText = text;
        return emitted;
    }

    public static native void nativeCommitText(String text, int newCursorPosition);

    public static native void nativeGenerateScancodeForUnichar(char c);
}
