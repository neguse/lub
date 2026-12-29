package lub;

import android.content.Context;
import android.graphics.Insets;
import android.os.Build;
import android.view.View;
import android.view.WindowInsets;
import org.libsdl.app.SDLActivity;
import org.libsdl.app.SDLSurface;

/**
 * The game on a phone. SDL also takes the edges where the system looks for its swipes out of the
 * safe area, but the picture is seen there and touches arrive. lub draws on all that is seen.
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
