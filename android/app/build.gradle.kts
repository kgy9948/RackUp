import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

android {
    namespace = "com.namulabs.rackup"
    compileSdk = 35
    defaultConfig {
        applicationId = "com.namulabs.rackup"
        minSdk = 26
        targetSdk = 35
        // 새 버전을 낼 때마다 둘 다 올림 (versionCode 가 그대로면 업데이트가 설치되지 않음)
        versionCode = 5
        versionName = "0.10.0"
        buildConfigField("String", "UPDATE_BASE", "\"" + ((findProperty("updateBase") as String?) ?: "") + "\"")   // 업데이트 시험용 주소 (배포판은 빈칸)
        buildConfigField("boolean", "SELF_UPDATE", "true")
    }
    // 배포 키: android/signing/keystore.properties + release.jks (저장소에 넣지 말 것 · 잃어버리면 업데이트 불가). 없으면 debug 키
    val ksFile = rootProject.file("signing/keystore.properties")
    val ks = Properties().apply { if (ksFile.exists()) ksFile.inputStream().use { load(it) } }
    signingConfigs {
        if (ksFile.exists()) create("release") {
            storeFile = rootProject.file("signing/" + ks.getProperty("storeFile"))
            storePassword = ks.getProperty("storePassword")
            keyAlias = ks.getProperty("keyAlias")
            keyPassword = ks.getProperty("keyPassword")
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17"; freeCompilerArgs += listOf("-opt-in=androidx.compose.foundation.layout.ExperimentalLayoutApi", "-opt-in=androidx.compose.foundation.ExperimentalFoundationApi") }
    buildFeatures { compose = true; buildConfig = true }
    testOptions { unitTests.isReturnDefaultValues = true }
    packaging { resources { excludes += listOf("META-INF/DEPENDENCIES", "META-INF/*.md", "META-INF/INDEX.LIST") } }
}

dependencies {
    implementation(platform("androidx.compose:compose-bom:2024.12.01"))
    implementation("androidx.core:core-ktx:1.15.0")
    implementation("androidx.activity:activity-compose:1.9.3")
    implementation("androidx.lifecycle:lifecycle-runtime-ktx:2.8.7")
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.foundation:foundation")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.9.0")
    implementation("com.squareup.okhttp3:okhttp:4.12.0")          // HTTPS · 웹소켓 (Apache 2.0)
    implementation("dev.rikka.shizuku:api:13.1.5")               // 셸 권한 (Apache 2.0 · 있을 때만 씀)
    implementation("dev.rikka.shizuku:provider:13.1.5")
    implementation("com.google.zxing:core:3.5.3")                 // QR 읽기 (Apache 2.0)
    implementation("androidx.camera:camera-camera2:1.4.1")        // QR 을 비추는 카메라 화면
    implementation("androidx.camera:camera-lifecycle:1.4.1")
    implementation("androidx.camera:camera-view:1.4.1")

    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20240303")
}
