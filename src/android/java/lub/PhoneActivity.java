package lub;

import android.content.Context;
import android.graphics.Insets;
import android.os.Build;
import android.view.Display;
import android.view.SurfaceHolder;
import android.view.View;
import android.view.WindowInsets;
import org.libsdl.app.SDLActivity;
import org.libsdl.app.SDLSurface;

/**
 * The game on a phone. SDL also takes the edges where the system looks for its swipes out of the
 * safe area, but the picture is seen there and touches arrive. lub draws on all that is seen.
 *
 * <p>Many phones show an app 60 times a second unless it asks for more. lub draws one frame for
 * each time the display shows one, so it asks for all that the display has.
 */
public class PhoneActivity extends SDLActivity {
    @Override
    protected SDLSurface createSDLSurface(Context context) {
        return new Surface(context);
    }

    private static class Surface extends SDLSurface {
        Surface(Context context) {
            super(context);
        }

        // Each new surface starts without a rate
        @Override
        public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) {
            // Before Android 11 the system alone chooses the rate
            if (Build.VERSION.SDK_INT >= 30) {
                // The setting of the user for the display still wins
                holder.getSurface().setFrameRate(highestRate(),
                    android.view.Surface.FRAME_RATE_COMPATIBILITY_DEFAULT);
            }
            super.surfaceChanged(holder, format, width, height);
        }

        private float highestRate() {
            float highest = 0; // 0 leaves the choice to the system
            for (Display.Mode mode : mDisplay.getSupportedModes()) {
                highest = Math.max(highest, mode.getRefreshRate());
            }
            return highest;
        }

        @Override
        public WindowInsets onApplyWindowInsets(View view, WindowInsets insets) {
            // SDL reads no insets before Android 11
            if (Build.VERSION.SDK_INT >= 30) {
                int swipes = WindowInsets.Type.systemGestures()
                    | WindowInsets.Type.mandatorySystemGestures()
                    | WindowInsets.Type.tappableElement();
                super.onApplyWindowInsets(view,
                    new WindowInsets.Builder(insets).setInsets(swipes, Insets.NONE).build());
            }
            return insets;
        }
    }
}
