using System.Collections.Generic;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidXFileProvider = AndroidX.Core.Content.FileProvider;
using AndroidView = Android.Views.View;
using AndroidListView = Android.Widget.ListView;

namespace SmartBoyDumperMAUI.Platforms.Android
{
    public static class ShareSheet
    {
        private const string MimeType = "application/octet-stream";
        private const string CacheFolder = "share";

        public static void Show(Activity activity, string romPath, global::Android.Net.Uri? savedUri)
        {
            if (!System.IO.File.Exists(romPath))
            {
                throw new System.IO.FileNotFoundException("ROM file no longer exists.", romPath);
            }

            var uri = savedUri ?? CreateCacheUri(activity, romPath);
            var fileName = System.IO.Path.GetFileName(romPath);
            var sendIntent = BuildSendIntent(uri, fileName);

            var targets = QueryTargets(activity, sendIntent);
            if (targets.Count == 0)
            {
                activity.StartActivity(Intent.CreateChooser(sendIntent, "Share ROM"));
                return;
            }

            var dialog = new Dialog(activity);
            dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);
            dialog.SetContentView(BuildContent(activity, dialog, fileName, sendIntent, targets));
            dialog.Show();

            var window = dialog.Window;
            if (window != null)
            {
                window.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
                window.SetGravity(GravityFlags.Top);
                window.SetBackgroundDrawable(new ColorDrawable(global::Android.Graphics.Color.Transparent));
            }
        }

        private static Intent BuildSendIntent(global::Android.Net.Uri uri, string fileName)
        {
            var sendIntent = new Intent(Intent.ActionSend);
            sendIntent.SetType(MimeType);
            sendIntent.PutExtra(Intent.ExtraStream, uri);
            sendIntent.ClipData = ClipData.NewUri(global::Android.App.Application.Context.ContentResolver, fileName, uri);
            sendIntent.AddFlags(ActivityFlags.GrantReadUriPermission);
            return sendIntent;
        }

        private static List<ResolveInfo> QueryTargets(Activity activity, Intent sendIntent)
        {
            var packageManager = activity.PackageManager!;
            return packageManager.QueryIntentActivities(sendIntent, PackageInfoFlags.MatchDefaultOnly)
                .Where(info => info.ActivityInfo != null &&
                               info.ActivityInfo.PackageName != activity.PackageName)
                .OrderBy(info => info.LoadLabel(packageManager)?.ToString(), System.StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static AndroidView BuildContent(
            Activity activity,
            Dialog dialog,
            string fileName,
            Intent sendIntent,
            List<ResolveInfo> targets)
        {
            var density = activity.Resources?.DisplayMetrics?.Density ?? 1f;
            int Dp(int value) => (int)(value * density);

            var card = new LinearLayout(activity)
            {
                Orientation = Orientation.Vertical
            };
            card.SetPadding(Dp(16), Dp(16), Dp(16), Dp(8));
            card.SetBackgroundColor(global::Android.Graphics.Color.White);

            var title = new TextView(activity)
            {
                Text = "Share ROM",
                TextSize = 18,
                Typeface = global::Android.Graphics.Typeface.DefaultBold
            };
            title.SetTextColor(global::Android.Graphics.Color.ParseColor("#1A1D29"));
            card.AddView(title);

            var subtitle = new TextView(activity)
            {
                Text = fileName,
                TextSize = 12
            };
            subtitle.SetTextColor(global::Android.Graphics.Color.ParseColor("#6B7080"));
            subtitle.SetPadding(0, Dp(2), 0, Dp(8));
            card.AddView(subtitle);

            var list = new AndroidListView(activity)
            {
                Adapter = new TargetAdapter(activity, targets, sendIntent, dialog),
                DividerHeight = Dp(1),
                Divider = new ColorDrawable(global::Android.Graphics.Color.ParseColor("#EEF0F5")),
                LayoutParameters = new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent, Dp(320))
            };
            card.AddView(list);

            return card;
        }

        private static global::Android.Net.Uri CreateCacheUri(Context context, string romPath)
        {
            var shareDir = System.IO.Path.Combine(FileSystem.Current.CacheDirectory, CacheFolder);
            System.IO.Directory.CreateDirectory(shareDir);

            foreach (var oldFile in System.IO.Directory.EnumerateFiles(shareDir))
            {
                try
                {
                    System.IO.File.Delete(oldFile);
                }
                catch (System.IO.IOException)
                {
                    // Old cache files are best-effort cleanup.
                }
            }

            var fileName = System.IO.Path.GetFileName(romPath);
            var cachePath = System.IO.Path.Combine(shareDir, fileName);
            System.IO.File.Copy(romPath, cachePath, overwrite: true);

            var authority = $"{context.PackageName}.fileProvider";
            return AndroidXFileProvider.GetUriForFile(context, authority, new Java.IO.File(cachePath));
        }

        private sealed class TargetAdapter : BaseAdapter
        {
            private readonly Activity _activity;
            private readonly List<ResolveInfo> _targets;
            private readonly Intent _sendIntent;
            private readonly Dialog _dialog;

            public TargetAdapter(Activity activity, List<ResolveInfo> targets, Intent sendIntent, Dialog dialog)
            {
                _activity = activity;
                _targets = targets;
                _sendIntent = sendIntent;
                _dialog = dialog;
            }

            public override int Count => _targets.Count;

            public override Java.Lang.Object? GetItem(int position) => null;

            public override long GetItemId(int position) => position;

            public override AndroidView GetView(int position, AndroidView? convertView, ViewGroup? parent)
            {
                var target = _targets[position];
                var packageManager = _activity.PackageManager!;

                var row = new LinearLayout(_activity)
                {
                    Orientation = Orientation.Horizontal
                };
                var density = _activity.Resources?.DisplayMetrics?.Density ?? 1f;
                int Dp(int value) => (int)(value * density);
                row.SetPadding(Dp(8), Dp(10), Dp(8), Dp(10));
                row.Clickable = true;

                var icon = new ImageView(_activity);
                var drawable = target.LoadIcon(packageManager);
                if (drawable != null)
                {
                    icon.SetImageDrawable(drawable);
                }
                icon.LayoutParameters = new LinearLayout.LayoutParams(Dp(40), Dp(40));
                icon.SetScaleType(ImageView.ScaleType.CenterInside);
                row.AddView(icon);

                var label = new TextView(_activity)
                {
                    Text = target.LoadLabel(packageManager)?.ToString() ?? target.ActivityInfo?.PackageName,
                    TextSize = 15
                };
                label.SetTextColor(global::Android.Graphics.Color.ParseColor("#1A1D29"));
                label.SetPadding(Dp(12), 0, 0, 0);
                label.Gravity = GravityFlags.CenterVertical;
                row.AddView(label);

                row.Click += (_, _) =>
                {
                    var launchIntent = new Intent(_sendIntent);
                    launchIntent.SetComponent(new ComponentName(target.ActivityInfo!.PackageName!, target.ActivityInfo.Name!));
                    _dialog.Dismiss();
                    _activity.StartActivity(launchIntent);
                };

                return row;
            }
        }
    }
}
