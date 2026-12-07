using System;

namespace RVTuk.Core.WallFinishes
{
    /// <summary>
    /// The material's Mark written beside the middle of each finish line: whether it fits along the
    /// line, the angle it is drawn at, and which way it stands off the line.
    /// </summary>
    public static class FinishMarkLabel
    {
        /// <summary>
        /// A character's width as a share of the text size. Revit's text size is about the height
        /// of a capital; in Arial a capital or digit is 0.8–1.3 of that, so 0.9 is an estimate on the
        /// generous side for the short codes a Mark holds.
        /// </summary>
        public const double CharWidthFactor = 0.9;

        /// <summary>
        /// True when <paramref name="mark"/> fits on a line <paramref name="lineLength"/> long, with
        /// half a text size clear at each end. Text size is on paper; it is drawn
        /// <paramref name="viewScale"/> times larger in the model. All lengths in the same unit.
        /// An estimate: Revit gives no text width before the text exists.
        /// </summary>
        public static bool Fits(string mark, double lineLength, double textSize, double widthScale, int viewScale)
        {
            if (string.IsNullOrWhiteSpace(mark) || textSize <= 0 || viewScale <= 0) return false;
            double onPaper = mark.Trim().Length * CharWidthFactor * textSize * (widthScale > 0 ? widthScale : 1)
                             + textSize;
            return onPaper * viewScale <= lineLength;
        }

        /// <summary>Folds a direction from (−π, π] into (−π/2, π/2], so the text never reads upside down.
        /// A vertical line a hair off true still reads upwards, like its neighbours.</summary>
        public static double ReadableAngle(double angle)
        {
            const double hair = 0.001;
            if (angle > Math.PI / 2 + hair) return angle - Math.PI;
            if (angle <= -Math.PI / 2 + hair) return angle + Math.PI;
            return angle;
        }

        /// <summary>
        /// Whether a text on the line's open side stands above the line as it is read, rather than
        /// hanging below it. Left of the line is above, unless the text was turned round to be readable.
        /// </summary>
        public static bool SitsAbove(double direction, bool openOnLeft) =>
            (ReadableAngle(direction) == direction) == openOnLeft;
    }
}
