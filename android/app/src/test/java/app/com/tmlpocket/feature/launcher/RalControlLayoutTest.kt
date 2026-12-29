package app.com.tmlpocket.feature.launcher

import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class RalControlLayoutTest {
    private fun convert(layout: String): List<JSONObject> {
        val pack = RalControlLayout.readLayout(layout.byteInputStream(), "sample.json")
        val controls = pack.profile.getJSONArray("CustomPresets").getJSONObject(0).getJSONArray("Controls")
        return List(controls.length()) { controls.getJSONObject(it) }
    }

    private fun data(control: JSONObject): JSONObject =
        control.getJSONObject("Launcher").getJSONObject("Data")

    @Test fun dpadMousewheelAndTextSurviveImport() {
        val controls = convert(
            """{"name":"pack","version":3,"controls":[
              {"type":"dpad","name":"pad","x":0.1,"y":0.6,"width":0.2,"height":0.2,"mode":"KEYBOARD",
               "upKeycode":"KEYBOARD_W","downKeycode":"KEYBOARD_S","leftKeycode":"KEYBOARD_A",
               "rightKeycode":"MOUSE_LEFT","style":"ROUND","showLabels":true},
              {"type":"mousewheel","name":"wheel","x":0.8,"y":0.4,"width":0.1,"height":0.3,
               "orientation":"HORIZONTAL","reverseDirection":true,"scrollSensitivity":25,"scrollRatio":2},
              {"type":"text","name":"label","x":0.4,"y":0.1,"width":0.3,"height":0.08,
               "displayText":"Boss HP","shape":"CIRCLE"}
            ]}""",
        )
        assertEquals(listOf("DPad", "Mousewheel", "Text"), controls.map { it.getString("Kind") })
        assertEquals("MOUSE_LEFT", data(controls[0]).getString("rightKeycode"))
        assertTrue(data(controls[0]).getBoolean("showLabels"))
        assertEquals("HORIZONTAL", data(controls[1]).getString("orientation"))
        assertEquals(25, data(controls[1]).getInt("scrollSensitivity"))
        assertEquals("Boss HP", data(controls[2]).getString("displayText"))
    }

    @Test fun gamepadControlsAreSkippedNotFatal() {
        val controls = convert(
            """{"controls":[
              {"type":"button","name":"a","x":0.1,"y":0.1,"width":0.1,"height":0.1,
               "mode":"GAMEPAD","keycode":"XBOX_BUTTON_A"},
              {"type":"dpad","name":"pad","x":0.2,"y":0.2,"width":0.2,"height":0.2,
               "mode":"KEYBOARD","upKeycode":"XBOX_BUTTON_DPAD_UP"},
              {"type":"joystick","name":"stick","x":0.3,"y":0.3,"width":0.2,"height":0.2,
               "mode":"GAMEPAD","isRightStick":true},
              {"type":"button","name":"jump","x":0.8,"y":0.8,"width":0.1,"height":0.1,
               "mode":"KEYBOARD","keycode":"KEYBOARD_SPACE"}
            ]}""",
        )
        assertEquals(1, controls.size)
        assertEquals("jump", data(controls[0]).getString("name"))
    }

    @Test fun specialBindingsAndAlphaHitTestArePreserved() {
        val controls = convert(
            """{"controls":[
              {"type":"button","name":"keys","x":0.1,"y":0.1,"width":0.1,"height":0.1,
               "mode":"KEYBOARD","keycode":"SPECIAL_KEYBOARD","useTextureAlphaHitTest":true},
              {"type":"button","name":"right","x":0.2,"y":0.1,"width":0.1,"height":0.1,
               "mode":"KEYBOARD","keycode":"SPECIAL_TOUCHPAD_RIGHT_BUTTON","isPassThrough":true}
            ]}""",
        )
        assertEquals("SPECIAL_KEYBOARD", data(controls[0]).getString("keycode"))
        assertTrue(data(controls[0]).getBoolean("useTextureAlphaHitTest"))
        assertEquals("SPECIAL_TOUCHPAD_RIGHT_BUTTON", data(controls[1]).getString("keycode"))
        assertTrue(data(controls[1]).getBoolean("isPassThrough"))
    }
}
