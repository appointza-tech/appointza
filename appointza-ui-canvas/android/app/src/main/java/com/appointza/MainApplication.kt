package com.appointza

import android.app.Activity
import android.app.Application
import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Context
import android.os.Build
import android.os.Bundle

class MainApplication : Application() {

  companion object {
    const val DEFAULT_NOTIFICATION_CHANNEL_ID = "fcm_default_channel"
    private const val DEFAULT_NOTIFICATION_CHANNEL_NAME = "Default Notifications"

    @Volatile
    private var startedActivityCount = 0

    fun isAppInForeground(): Boolean = startedActivityCount > 0
  }

  override fun onCreate() {
    super.onCreate()
    createDefaultNotificationChannel()
    registerActivityLifecycleCallbacks(object : ActivityLifecycleCallbacks {
      override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) = Unit

      override fun onActivityStarted(activity: Activity) {
        startedActivityCount += 1
      }

      override fun onActivityResumed(activity: Activity) = Unit

      override fun onActivityPaused(activity: Activity) = Unit

      override fun onActivityStopped(activity: Activity) {
        startedActivityCount = maxOf(0, startedActivityCount - 1)
      }

      override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) = Unit

      override fun onActivityDestroyed(activity: Activity) = Unit
    })
  }

  private fun createDefaultNotificationChannel() {
    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
      val notificationManager = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
      if (notificationManager.getNotificationChannel(DEFAULT_NOTIFICATION_CHANNEL_ID) == null) {
        val channel = NotificationChannel(
          DEFAULT_NOTIFICATION_CHANNEL_ID,
          DEFAULT_NOTIFICATION_CHANNEL_NAME,
          NotificationManager.IMPORTANCE_HIGH
        ).apply {
          description = "Appointment Notifications"
        }
        notificationManager.createNotificationChannel(channel)
      }
    }
  }
}
