using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Collections.Specialized;

namespace FrameShelf {
    // Realize only the visible rows while retaining ListBox keyboard and multi-selection semantics.
    public sealed class Tiles : VirtualizingPanel, IScrollInfo {
        public static readonly DependencyProperty PhotosOnlyProperty = DependencyProperty.RegisterAttached(
            "PhotosOnly", typeof(bool), typeof(Tiles), new FrameworkPropertyMetadata(false,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static void SetPhotosOnly(DependencyObject owner, bool value) { owner.SetValue(PhotosOnlyProperty, value); }
        public static bool GetPhotosOnly(DependencyObject owner) { return (bool)owner.GetValue(PhotosOnlyProperty); }

        public static readonly DependencyProperty TileWidthProperty = DependencyProperty.RegisterAttached(
            "TileWidth", typeof(double), typeof(Tiles), new FrameworkPropertyMetadata(194.0,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static void SetTileWidth(DependencyObject owner, double value) { owner.SetValue(TileWidthProperty, value); }
        public static double GetTileWidth(DependencyObject owner) { return (double)owner.GetValue(TileWidthProperty); }
        // Full and portrait modes preserve whole pictures; only explicit crop mode fills a landscape card.
        public static readonly DependencyProperty ThumbnailLayoutProperty = DependencyProperty.RegisterAttached(
            "ThumbnailLayout", typeof(int), typeof(Tiles), new FrameworkPropertyMetadata(0,
                FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static void SetThumbnailLayout(DependencyObject owner,int value) { owner.SetValue(ThumbnailLayoutProperty,value); }
        public static int GetThumbnailLayout(DependencyObject owner) { return (int)owner.GetValue(ThumbnailLayoutProperty); }
        internal static double ThumbnailRatio(int value) => value == 2 ? .72 : value == 1 ? 1.35 : 1.0;
        double offset, width, height, total, row = 208;
        int columns=1;
        ItemsControl Owner {get{return ItemsControl.GetItemsOwner(this);}}
        protected override Size MeasureOverride(Size available){
            width=double.IsInfinity(available.Width)?800:Math.Max(1,available.Width);
            height=double.IsInfinity(available.Height)?600:Math.Max(1,available.Height);
            int count = Owner.Items.Count;
            int nextColumns = Math.Max(1, (int)(width / Math.Max(100, GetTileWidth(this))));
            double nextRow = Math.Round((width / nextColumns - 14) * ThumbnailRatio(GetThumbnailLayout(this))) + 15 + (GetPhotosOnly(this) ? 0 : 32);
            if (nextColumns != columns || nextRow != row) {
                offset = (FirstIndex / nextColumns + offset / row % 1) * nextRow;
                columns = nextColumns;
                row = nextRow;
            }
            total = Math.Ceiling(count / (double)columns) * row;
            offset = Math.Min(offset, Math.Max(0, total - height));
            int first = Math.Min(count, FirstIndex);
            int last = Math.Min(count - 1, (int)Math.Ceiling((offset + height) / row) * columns + columns - 1);
            var children=InternalChildren;
            var gen=ItemContainerGenerator;
            for(int i=children.Count-1;i>=0;i--){
                var pos=new GeneratorPosition(i,0);int index=gen.IndexFromGeneratorPosition(pos);
                if(index<first||index>last){gen.Remove(pos,1);RemoveInternalChildRange(i,1);}
            }
            if(first<=last){
                var start=gen.GeneratorPositionFromIndex(first);
                int slot=start.Offset==0?start.Index:start.Index+1;
                using(gen.StartAt(start,GeneratorDirection.Forward,true)){
                    for(int index=first;index<=last;index++,slot++){
                        bool fresh;var child=(UIElement)gen.GenerateNext(out fresh);
                        if(fresh){if(slot>=InternalChildren.Count)AddInternalChild(child);else InsertInternalChild(slot,child);gen.PrepareItemContainer(child);}
                        child.Measure(new Size(width / columns, row));
                    }
                }
            }
            if(ScrollOwner!=null)ScrollOwner.InvalidateScrollInfo();
            return new Size(width,height);
        }
        protected override Size ArrangeOverride(Size size){
            for(int i=0;i<InternalChildren.Count;i++){
                int n=ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i,0));
                InternalChildren[i].Arrange(new Rect((n % columns) * width / columns, (n / columns) * row - offset, width / columns, row));
            }return size;
        }
        protected override void OnItemsChanged(object sender,ItemsChangedEventArgs e){
            base.OnItemsChanged(sender,e);
            if(e.Action==NotifyCollectionChangedAction.Remove||e.Action==NotifyCollectionChangedAction.Replace)
                RemoveInternalChildRange(e.Position.Index,e.ItemUICount);
            else if(e.Action==NotifyCollectionChangedAction.Move)RemoveInternalChildRange(e.OldPosition.Index,e.ItemUICount);
            InvalidateMeasure();
        }
        protected override void BringIndexIntoView(int index){double y=(index/columns)*row;
            if(y<offset)SetVerticalOffset(y);else if(y+row>offset+height)SetVerticalOffset(y+row-height);}
        public int FirstIndex {get{return (int)(offset/row)*columns;}}
        internal int ColumnCount { get { return columns; } }
        internal int VisibleRows { get { return Math.Max(1, (int)(height / row)); } }
        internal void RevealIndex(int index) { BringIndexIntoView(index); }
        public void AlignIndex(int index){SetVerticalOffset((index/columns)*row);}
        public Rect MakeVisible(Visual visual,Rect rectangle){
            var child=ItemsControl.ContainerFromElement(Owner,visual) as ListBoxItem;
            if(child!=null){int i=Owner.ItemContainerGenerator.IndexFromContainer(child);if(i>=0)BringIndexIntoView(i);}
            return rectangle;
        }
        public void SetVerticalOffset(double value){double next=Math.Max(0,Math.Min(value,Math.Max(0,total-height)));if(next!=offset){offset=next;InvalidateMeasure();if(ScrollOwner!=null)ScrollOwner.InvalidateScrollInfo();}}
        public void LineUp(){SetVerticalOffset(offset-46);}public void LineDown(){SetVerticalOffset(offset+46);}
        public void MouseWheelUp(){SetVerticalOffset(offset-120);}public void MouseWheelDown(){SetVerticalOffset(offset+120);}
        public void PageUp(){SetVerticalOffset(offset-height);}public void PageDown(){SetVerticalOffset(offset+height);}
        public double ExtentHeight{get{return total;}} public double ViewportHeight{get{return height;}} public double VerticalOffset{get{return offset;}}
        public double ExtentWidth{get{return width;}} public double ViewportWidth{get{return width;}} public double HorizontalOffset{get{return 0;}}
        public bool CanVerticallyScroll{get;set;} public bool CanHorizontallyScroll{get;set;}
        public ScrollViewer ScrollOwner{get;set;}
        public void SetHorizontalOffset(double v){}public void LineLeft(){}public void LineRight(){}public void PageLeft(){}public void PageRight(){}public void MouseWheelLeft(){}public void MouseWheelRight(){}
    }
}
