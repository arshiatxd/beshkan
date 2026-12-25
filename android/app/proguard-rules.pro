-keepclasseswithmembernames class * {
    native <methods>;
}
-keep class com.beshkan.app.core.** { *; }
-keep class com.google.zxing.** { *; }
-dontwarn org.conscrypt.**
-dontwarn org.openjsse.**
