for library in GLIB_2_0=glib-2.0 GOBJECT_2_0=gobject-2.0 GIO_2_0=gio-2.0 GMODULE_2_0=gmodule-2.0 GRAPHENE_GOBJECT_1_0=graphene-1.0 \
    CAIRO=cairo CAIRO_GOBJECT=cairo-gobject PANGO=pango-1.0 GDK_PIXBUF_2_0=gdk_pixbuf-2.0 GTK4=gtk-4 LIBADWAITA_1=adwaita-1; do
    export "SYSTEM_DEPS_${library%%=*}_NO_PKG_CONFIG=1" "SYSTEM_DEPS_${library%%=*}_LIB=${library#*=}"
done
