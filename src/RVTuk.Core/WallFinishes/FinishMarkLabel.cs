using System;

namespace RVTuk.Core.WallFinishes
{
    /// <summary>
    /// The material's Mark written in the middle of each finish line: whether it fits on the line,
    /// and the angle it is drawn at.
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

        /// <summary>Folds a direction from (−π, π] into (−π/2, π/2], so the text never reads upside down.</summary>
        public static double ReadableAngle(double angle)
        {
            if (angle > Math.PI / 2) return angle - Math.PI;
            if (angle <= -Math.PI / 2) return angle + Math.PI;
            return angle;
        }
    }
}
