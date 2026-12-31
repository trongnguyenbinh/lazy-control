import org.jetbrains.kotlin.gradle.dsl.JvmTarget
import org.jetbrains.kotlin.gradle.tasks.KotlinCompile

plugins {
    alias(libs.plugins.kotlin.jvm)
    `java-library`
}

val androidTenApi = JvmTarget.JVM_1_8
val testTarget = JvmTarget.JVM_17
val protocolSamples = rootProject.layout.projectDirectory.file("../protocol/pc-link-samples.json").asFile
val linkPeer = rootProject.layout.projectDirectory
    .file("../windows/tests/LinkPeer/bin/Debug/net10.0-windows10.0.22000.0/LinkPeer.exe").asFile

dependencies {
    api(libs.coroutines.core)
    implementation(libs.serialization.json)
    testImplementation(platform(libs.junit.bom))
    testImplementation(libs.junit.jupiter)
    testRuntimeOnly(libs.junit.launcher)
}

kotlin {
    compilerOptions {
        allWarningsAsErrors = true
    }
}

tasks.named<KotlinCompile>("compileKotlin") {
    compilerOptions {
        jvmTarget = androidTenApi
        freeCompilerArgs.add("-Xjdk-release=${androidTenApi.target}")
    }
}

tasks.named<KotlinCompile>("compileTestKotlin") {
    compilerOptions.jvmTarget = testTarget
}

tasks.compileJava {
    options.release = 8
}

tasks.compileTestJava {
    options.release = 17
}

tasks.test {
    useJUnitPlatform()
    inputs.file(protocolSamples)
    inputs.files(linkPeer)
    systemProperty("protocolSamples", protocolSamples.path)
    systemProperty("linkPeer", linkPeer.path)
}
