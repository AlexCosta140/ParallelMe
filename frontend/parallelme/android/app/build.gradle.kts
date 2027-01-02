import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

val releaseSigningFile = rootProject.file("key.properties")
val releaseSigning = if (releaseSigningFile.isFile) {
    Properties().apply {
        releaseSigningFile.inputStream().use { load(it) }
    }
} else {
    null
}

fun Properties.requireSigningProperty(name: String): String =
    getProperty(name)?.takeIf { it.isNotBlank() }
        ?: error("Preencha '$name' no arquivo android/key.properties.")

android {
    namespace = "com.example.parallelme"
    compileSdk = flutter.compileSdkVersion
    ndkVersion = flutter.ndkVersion

    compileOptions {
        isCoreLibraryDesugaringEnabled = true
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        applicationId = providers.gradleProperty("parallelmeApplicationId")
            .orElse("com.example.parallelme").get()
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        // Uses the version code from pubspec.yaml. When using split APKs, 1000 * ABI_VERSION
        // is added automatically by Flutter. (https://developer.android.com/studio/build/configure-apk-splits#configure-APK-versions)
        // You can force using the value of versionCode by specifying the `-P force-version-code-ignoring-abi=true`
        // flag during build.
        versionCode = flutter.versionCode
        versionName = flutter.versionName
    }

    if (releaseSigning != null) {
        signingConfigs.create("parallelmeRelease") {
            storeFile = rootProject.file(releaseSigning.requireSigningProperty("storeFile"))
            storePassword = releaseSigning.requireSigningProperty("storePassword")
            keyAlias = releaseSigning.requireSigningProperty("keyAlias")
            keyPassword = releaseSigning.requireSigningProperty("keyPassword")
        }
    }

    buildTypes {
        release {
            signingConfig = signingConfigs.findByName("parallelmeRelease")
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}

dependencies {
    coreLibraryDesugaring("com.android.tools:desugar_jdk_libs:2.1.4")
}
