using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace FrameShelf {
    // Render-only transitions never change layout, selection, focus or command timing.
    public static class Motion {
        internal static bool UserEnabled { get; set; } = true;
        // Default reads the actual OS accessibility preference. The test executable can
        // inject the two possible values without modifying the Windows installation.
        internal static Func<bool> SystemAnimationPreference = () => SystemParameters.ClientAreaAnimation;
        internal static bool Enabled => UserEnabled && SystemAnimationPreference() && !Theme.HighContrast;
        static DoubleAnimation Ease(double from, double to, int milliseconds) {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }
        internal static void Fade(FrameworkElement element, double from = .78, int milliseconds = 165) {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            if (Enabled) element.BeginAnimation(UIElement.OpacityProperty, Ease(from,1,milliseconds));
        }
        internal static void Present(FrameworkElement element, double offset = 8) {
            // These surfaces own their render transform; the actual image keeps its pan/zoom transform.
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            var translate = element.RenderTransform as TranslateTransform;
            if (translate == null || translate.IsFrozen) {
                translate = new TranslateTransform();
                element.RenderTransform = translate;
            }
            translate.BeginAnimation(TranslateTransform.YProperty, null);
            translate.Y = 0;
            if (!Enabled) return;
            element.BeginAnimation(UIElement.OpacityProperty, Ease(.82,1,180));
            translate.BeginAnimation(TranslateTransform.YProperty, Ease(offset,0,210));
        }
        static Motion() {
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler((sender,e) => {
                    if (!(sender is ContextMenu menu) || !ReferenceEquals(e.OriginalSource,menu)) return;
                    menu.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(() => {
                        if (menu.IsOpen && menu.Template?.FindName("MenuSurface", menu) is Border surface)
                            Present(surface, -5);
                    }));
                }));
        }

        public static readonly DependencyProperty AnimatePopupProperty = DependencyProperty.RegisterAttached(
            "AnimatePopup", typeof(bool), typeof(Motion), new PropertyMetadata(false, PopupChanged));
        public static void SetAnimatePopup(DependencyObject target,bool value) => target.SetValue(AnimatePopupProperty,value);
        public static bool GetAnimatePopup(DependencyObject target) => (bool)target.GetValue(AnimatePopupProperty);
        static void PopupChanged(DependencyObject d,DependencyPropertyChangedEventArgs e) {
            if (!(d is Popup popup)) return;
            popup.Opened -= PopupOpened;
            if ((bool)e.NewValue) popup.Opened += PopupOpened;
        }
        static void PopupOpened(object sender,EventArgs e) {
            var p=(Popup)sender;
            p.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(() => {
                if(p.IsOpen && p.Child is FrameworkElement element) Present(element,-5);
            }));
        }

        public static readonly DependencyProperty SlidingSelectionProperty = DependencyProperty.RegisterAttached(
            "SlidingSelection",typeof(bool),typeof(Motion),new PropertyMetadata(false,ListChanged));
        public static void SetSlidingSelection(DependencyObject owner,bool value) => owner.SetValue(SlidingSelectionProperty,value);
        public static bool GetSlidingSelection(DependencyObject owner) => (bool)owner.GetValue(SlidingSelectionProperty);
        static readonly DependencyProperty TrackerProperty=DependencyProperty.RegisterAttached(
            "Tracker",typeof(MotionRail),typeof(Motion),new PropertyMetadata(null));
        static void ListChanged(DependencyObject d,DependencyPropertyChangedEventArgs e) {
            if (!(d is ListBox list)) return;
            list.Loaded -= ListLoaded;
            list.SelectionChanged -= ListSelectionChanged;
            list.LayoutUpdated -= ListLayoutUpdated;
            if (list.GetValue(TrackerProperty) is MotionRail old) old.Detach();
            list.ClearValue(TrackerProperty);
            if (!(bool)e.NewValue) return;
            list.Loaded += ListLoaded;
            list.SelectionChanged += ListSelectionChanged;
            list.LayoutUpdated += ListLayoutUpdated;
            if(list.IsLoaded) TrackList(list);
        }
        static void ListLoaded(object sender,RoutedEventArgs e) => TrackList((ListBox)sender);
        static void ListSelectionChanged(object sender,SelectionChangedEventArgs e) {
            if (ReferenceEquals(sender,e.OriginalSource)) TrackList((ListBox)sender);
        }
        // LayoutUpdated's sender is not guaranteed to be the list; the rail itself handles
        // subsequent layout, so the only deferred setup is from Loaded/SelectionChanged.
        static void ListLayoutUpdated(object sender,EventArgs e) {
            if(sender is ListBox list && list.GetValue(TrackerProperty)==null && list.IsLoaded) TrackList(list);
        }
        static void TrackList(ListBox list) {
            if(list.Template?.FindName("PART_MotionLayer",list) is Canvas layer) {
                var rail = list.GetValue(TrackerProperty) as MotionRail;
                if(rail==null || !ReferenceEquals(rail.Layer,layer)) {
                    rail?.Detach();
                    bool vertical = list.Template.FindName("PART_VerticalMotion",list)!=null;
                    rail=new MotionRail(layer,vertical);
                    list.SetValue(TrackerProperty,rail);
                }
                var item=list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as FrameworkElement;
                if(item==null && list.SelectedItem is FrameworkElement own) item=own;
                rail.Select(list.SelectedIndex.ToString(),item);
            }
        }

        internal static void Move(TranslateTransform transform,DependencyProperty property,double value,bool animate) {
            double current=(double)transform.GetValue(property);
            transform.BeginAnimation(property,null);
            transform.SetValue(property,value);
            if(animate && Enabled && Math.Abs(current-value)>.5)
                transform.BeginAnimation(property,Ease(current,value,280),HandoffBehavior.SnapshotAndReplace);
        }
    }

    internal sealed class MotionRail {
        readonly Canvas layer;
        readonly Border pill;
        readonly TranslateTransform translation = new TranslateTransform();
        FrameworkElement target;
        string key;
        bool pending, positioned;
        Rect destination = Rect.Empty;
        internal Canvas Layer => layer;
        internal Border Pill => pill;
        internal Rect Destination => destination;
        internal MotionRail(Canvas canvas,bool vertical) {
            layer=canvas;
            pill=new Border { Name="MotionIndicator", CornerRadius=new CornerRadius(8),
                Visibility=Visibility.Collapsed, IsHitTestVisible=false, RenderTransform=translation };
            pill.SetResourceReference(Border.BackgroundProperty,vertical?"Tint":"Surface");
            if(vertical) {
                var mark=new Border {Width=3,Height=17,CornerRadius=new CornerRadius(2),HorizontalAlignment=HorizontalAlignment.Left,
                    VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,0,0)};
                mark.SetResourceReference(Border.BackgroundProperty,"Accent");pill.Child=mark;
            } else {
                pill.BorderThickness=new Thickness(1);pill.SetResourceReference(Border.BorderBrushProperty,"Edge");
            }
            Canvas.SetLeft(pill,0);Canvas.SetTop(pill,0);layer.Children.Add(pill);
            layer.LayoutUpdated+=OnLayout;
            layer.IsVisibleChanged+=(s,e)=>{if(!layer.IsVisible) Hide(); else Update();};
        }
        internal void Detach(){layer.LayoutUpdated-=OnLayout;layer.Children.Remove(pill);}
        internal void Select(string next,FrameworkElement element) {
            pending = pending || (positioned && key != next);
            key=next; target=element;
            // Avoid querying transforms prematurely while the container is being generated.
            Update();
        }
        void OnLayout(object sender,EventArgs e) { Update(); }
        void Hide() {
            if (!positioned && pill.Visibility==Visibility.Collapsed && destination.IsEmpty) return;
            pill.Visibility=Visibility.Collapsed;
            positioned=false;pending=false;destination=Rect.Empty;
            translation.BeginAnimation(TranslateTransform.XProperty,null);
            translation.BeginAnimation(TranslateTransform.YProperty,null);
        }
        void Update() {
            if (target==null || !target.IsVisible || !layer.IsVisible || target.ActualWidth<=0 || target.ActualHeight<=0) return;
            Rect rect;
            try {
                rect=target.TransformToVisual(layer).TransformBounds(new Rect(target.RenderSize));
                // A scrolled-out album must never paint its highlight over the fixed sidebar.
                var ancestor=VisualTreeHelper.GetParent(target);
                while(ancestor!=null && !ReferenceEquals(ancestor,layer)) {
                    if(ancestor is ScrollViewer scroll) {
                        Rect clip=scroll.TransformToVisual(layer).TransformBounds(new Rect(scroll.RenderSize));
                        if(rect.Top<clip.Top-1 || rect.Bottom>clip.Bottom+1) {Hide();return;}
                        break;
                    }
                    ancestor=VisualTreeHelper.GetParent(ancestor);
                }
            } catch(InvalidOperationException){return;}
            if(rect.IsEmpty || rect.Left<-.5 || rect.Top<-.5 || rect.Right>layer.ActualWidth+1 || rect.Bottom>layer.ActualHeight+1) {Hide();return;}
            // WPF can report fractional changes on repeated layout passes. Do not
            // invalidate measure or replace animation clocks for subpixel jitter.
            if(positioned && Math.Abs(destination.X-rect.X)<.25 && Math.Abs(destination.Y-rect.Y)<.25 &&
                Math.Abs(destination.Width-rect.Width)<.25 && Math.Abs(destination.Height-rect.Height)<.25) {pending=false;return;}
            bool animate=positioned&&pending;
            destination=rect;
            pill.Width=rect.Width;pill.Height=rect.Height;
            pill.Visibility=Visibility.Visible;
            Motion.Move(translation,TranslateTransform.XProperty,rect.X,animate);
            Motion.Move(translation,TranslateTransform.YProperty,rect.Y,animate);
            pending=false;positioned=true;
        }
    }
}
