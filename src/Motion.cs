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
        static void Tween(FrameworkElement element,DependencyProperty property,double value,int milliseconds) {
            double current=(double)element.GetValue(property);
            element.BeginAnimation(property,null);
            element.SetValue(property,value);
            if(Enabled && element.IsVisible && Math.Abs(current-value)>.015)
                element.BeginAnimation(property,Ease(current,value,milliseconds),HandoffBehavior.SnapshotAndReplace);
        }
        internal static void Fade(FrameworkElement element, double from = .78, int milliseconds = 165) {
            double previous=element.Opacity;
            bool interrupted=element.HasAnimatedProperties;
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            if (Enabled) element.BeginAnimation(UIElement.OpacityProperty, Ease(interrupted?Math.Min(previous,.98):from,1,milliseconds));
        }
        static TranslateTransform Translation(FrameworkElement element) {
            var translate=element.RenderTransform as TranslateTransform;
            if(translate==null || translate.IsFrozen) {translate=new TranslateTransform();element.RenderTransform=translate;}
            return translate;
        }
        internal static void Present(FrameworkElement element,double offset=8) {
            var translate=Translation(element);
            double from=translate.HasAnimatedProperties && Math.Abs(translate.Y)>.1?translate.Y:offset;
            translate.BeginAnimation(TranslateTransform.YProperty,null);
            translate.Y=0;
            if(!Enabled) {element.BeginAnimation(UIElement.OpacityProperty,null);element.Opacity=1;return;}
            Fade(element,.88,190);
            translate.BeginAnimation(TranslateTransform.YProperty,Ease(from,0,240),HandoffBehavior.SnapshotAndReplace);
        }
        // Layout settles once; only a render transform moves the new workspace.
        // Rapid reversals continue from the current rendered position and never
        // animate the width/measure of a virtualized photo grid per frame.
        internal static void Reposition(FrameworkElement element,double delta) {
            var t=Translation(element);
            double from=t.X+delta;
            t.BeginAnimation(TranslateTransform.XProperty,null);t.X=0;
            if(Enabled && Math.Abs(from)>.5)t.BeginAnimation(TranslateTransform.XProperty,Ease(from,0,270),HandoffBehavior.SnapshotAndReplace);
        }
        internal static void Pulse(FrameworkElement element) {
            if(!Enabled)return;
            var scale=element.RenderTransform as ScaleTransform;
            if(scale==null || scale.IsFrozen) {scale=new ScaleTransform(1,1);element.RenderTransform=scale;element.RenderTransformOrigin=new Point(.5,.5);}
            foreach(var prop in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty}) {
                scale.BeginAnimation(prop,null);scale.SetValue(prop,1d);
                scale.BeginAnimation(prop,Ease(.96,1,175),HandoffBehavior.SnapshotAndReplace);
            }
        }
        // Paint a thin position marker at rest, then widen it under the pointer.
        // The native thumb, track, hit area and gallery layout never change size.
        public static readonly DependencyProperty GripScaleProperty=DependencyProperty.RegisterAttached(
            "GripScale",typeof(double),typeof(Motion),new PropertyMetadata(1d,(d,e)=>{
                if(!(d is FrameworkElement grip))return;
                var scale=grip.RenderTransform as ScaleTransform;
                if(scale==null || scale.IsFrozen) {scale=new ScaleTransform();grip.RenderTransform=scale;}
                double from=scale.ScaleX, to=(double)e.NewValue;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);scale.ScaleX=to;
                if(Enabled && grip.IsVisible && Math.Abs(from-to)>.015)
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,Ease(from,to,140),HandoffBehavior.SnapshotAndReplace);
            }));
        public static void SetGripScale(DependencyObject element,double value)=>element.SetValue(GripScaleProperty,value);
        public static double GetGripScale(DependencyObject element)=>(double)element.GetValue(GripScaleProperty);
        public static readonly DependencyProperty OpacityTargetProperty=DependencyProperty.RegisterAttached(
            "OpacityTarget",typeof(double),typeof(Motion),new PropertyMetadata(0d,(d,e)=>{
                if(d is FrameworkElement element) Tween(element,UIElement.OpacityProperty,(double)e.NewValue,135);
            }));
        public static void SetOpacityTarget(DependencyObject element,double value)=>element.SetValue(OpacityTargetProperty,value);
        public static double GetOpacityTarget(DependencyObject element)=>(double)element.GetValue(OpacityTargetProperty);
        public static readonly DependencyProperty RevealProperty=DependencyProperty.RegisterAttached(
            "Reveal",typeof(bool),typeof(Motion),new PropertyMetadata(false,(d,e)=>{
                if(!(d is FrameworkElement element))return;
                element.IsVisibleChanged-=RevealChanged;
                if((bool)e.NewValue) element.IsVisibleChanged+=RevealChanged;
            }));
        public static void SetReveal(DependencyObject element,bool value)=>element.SetValue(RevealProperty,value);
        public static bool GetReveal(DependencyObject element)=>(bool)element.GetValue(RevealProperty);
        static void RevealChanged(object sender,DependencyPropertyChangedEventArgs e) {
            var element=(FrameworkElement)sender;
            if((bool)e.NewValue && element.IsLoaded) Fade(element,.25,150);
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
                transform.BeginAnimation(property,Ease(current,value,245),HandoffBehavior.SnapshotAndReplace);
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
            layer.IsVisibleChanged+=OnVisibility;
        }
        internal void Detach(){layer.LayoutUpdated-=OnLayout;layer.IsVisibleChanged-=OnVisibility;Hide();layer.Children.Remove(pill);}
        internal void Select(string next,FrameworkElement element) {
            pending = pending || (positioned && key != next);
            key=next; target=element;
            // Avoid querying transforms prematurely while the container is being generated.
            Update();
        }
        void OnLayout(object sender,EventArgs e) { Update(); }
        void OnVisibility(object sender,DependencyPropertyChangedEventArgs e) { if(!layer.IsVisible) Hide(); else Update(); }
        void Hide() {
            if (!positioned && pill.Visibility==Visibility.Collapsed && destination.IsEmpty) return;
            pill.Visibility=Visibility.Collapsed;
            positioned=false;pending=false;destination=Rect.Empty;
            translation.BeginAnimation(TranslateTransform.XProperty,null);
            translation.BeginAnimation(TranslateTransform.YProperty,null);
        }
        void Update() {
            if (target==null || !target.IsVisible || !layer.IsVisible) {Hide();return;}
            if(target.ActualWidth<=0 || target.ActualHeight<=0)return;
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
            } catch(InvalidOperationException){Hide();return;}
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
