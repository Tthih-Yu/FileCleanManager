package com.example.clean

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.provider.Settings
import android.view.Menu
import android.view.MenuItem
import android.view.WindowManager
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.core.view.WindowCompat
import androidx.lifecycle.ViewModelProvider
import androidx.navigation.findNavController
import androidx.navigation.fragment.NavHostFragment
import androidx.navigation.ui.AppBarConfiguration
import androidx.navigation.ui.navigateUp
import androidx.navigation.ui.setupActionBarWithNavController
import androidx.navigation.ui.setupWithNavController
import com.example.clean.data.StorageViewModel
import com.example.clean.databinding.ActivityMainBinding
import com.google.android.material.floatingactionbutton.FloatingActionButton
import com.google.android.material.snackbar.Snackbar

class MainActivity : AppCompatActivity() {

    private lateinit var appBarConfiguration: AppBarConfiguration
    private lateinit var binding: ActivityMainBinding
    private lateinit var storageViewModel: StorageViewModel
    private var lastNotice: String? = null

    private val permissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestMultiplePermissions()
    ) {
        refreshStoragePermission()
        if (hasStorageAccess()) {
            navigateToOverview()
            storageViewModel.scanStorage()
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        storageViewModel = ViewModelProvider(this)[StorageViewModel::class.java]
        setContentView(binding.root)
        applySystemBars()
        observeNotices()
        setSupportActionBar(binding.appBarMain.toolbar)
        refreshStoragePermission()

        findViewById<FloatingActionButton>(R.id.fab)?.setOnClickListener {
            scanOrRequestStorageAccess()
        }

        val navHostFragment =
            (supportFragmentManager.findFragmentById(R.id.nav_host_fragment_content_main) as NavHostFragment?)!!
        val navController = navHostFragment.navController

        binding.navView?.let {
            appBarConfiguration = AppBarConfiguration(
                setOf(
                    R.id.nav_transform, R.id.nav_reflow, R.id.nav_slideshow, R.id.nav_settings
                ),
                binding.drawerLayout
            )
            setupActionBarWithNavController(navController, appBarConfiguration)
            it.setupWithNavController(navController)
        }

        binding.appBarMain.contentMain.bottomNavView?.let {
            appBarConfiguration = AppBarConfiguration(
                setOf(
                    R.id.nav_transform, R.id.nav_reflow, R.id.nav_slideshow, R.id.nav_settings
                )
            )
            setupActionBarWithNavController(navController, appBarConfiguration)
            it.setupWithNavController(navController)
        }
    }

    override fun onResume() {
        super.onResume()
        applySystemBars()
        val hadAccess = storageViewModel.state.value?.hasStorageAccess == true
        refreshStoragePermission()
        if (!hadAccess && hasStorageAccess() && storageViewModel.state.value?.report?.totalFiles == 0) {
            navigateToOverview()
            storageViewModel.scanStorage()
        }
    }

    fun scanOrRequestStorageAccess() {
        navigateToOverview()
        if (hasStorageAccess()) {
            storageViewModel.scanStorage()
        } else {
            requestStorageAccess()
        }
    }

    fun requestStorageAccess() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            val appSettingsIntent = Intent(
                Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION,
                Uri.parse("package:$packageName")
            )
            runCatching { startActivity(appSettingsIntent) }
                .onFailure {
                    startActivity(Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION))
                }
        } else {
            permissionLauncher.launch(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE))
        }
    }

    fun hasStorageAccess(): Boolean {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            Environment.isExternalStorageManager()
        } else {
            ContextCompat.checkSelfPermission(
                this,
                Manifest.permission.READ_EXTERNAL_STORAGE
            ) == PackageManager.PERMISSION_GRANTED
        }
    }

    private fun refreshStoragePermission() {
        storageViewModel.refreshPermission(hasStorageAccess())
    }

    private fun observeNotices() {
        storageViewModel.state.observe(this) { state ->
            if (state.isScanning) return@observe
            val notice = state.notice
            if (notice.isNullOrBlank()) {
                lastNotice = null
                return@observe
            }
            if (notice == lastNotice) return@observe
            lastNotice = notice
            val snackbar = Snackbar.make(binding.root, notice, Snackbar.LENGTH_LONG)
            val anchor = binding.appBarMain.contentMain.bottomNavView
                ?: findViewById<FloatingActionButton>(R.id.fab)
            anchor?.let { snackbar.setAnchorView(it) }
            snackbar.show()
            storageViewModel.clearNotice()
        }
    }

    private fun applySystemBars() {
        window.statusBarColor = Color.TRANSPARENT
        val surfaceColor = ContextCompat.getColor(this, R.color.card_surface)
        window.decorView.setBackgroundColor(surfaceColor)
        window.navigationBarColor = surfaceColor
        window.clearFlags(
            WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or
                WindowManager.LayoutParams.FLAG_TRANSLUCENT_STATUS or
                WindowManager.LayoutParams.FLAG_TRANSLUCENT_NAVIGATION
        )
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
            window.attributes = window.attributes.apply {
                layoutInDisplayCutoutMode =
                    WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_NEVER
            }
        }
        WindowCompat.setDecorFitsSystemWindows(window, true)
        WindowCompat.getInsetsController(window, window.decorView).apply {
            isAppearanceLightStatusBars = true
            isAppearanceLightNavigationBars = true
        }
    }

    private fun navigateToOverview() {
        runCatching {
            val navController = findNavController(R.id.nav_host_fragment_content_main)
            if (navController.currentDestination?.id == R.id.nav_transform) return
            if (!navController.popBackStack(R.id.nav_transform, false)) {
                navController.navigate(R.id.nav_transform)
            }
        }
    }

    override fun onCreateOptionsMenu(menu: Menu): Boolean {
        super.onCreateOptionsMenu(menu)
        menuInflater.inflate(R.menu.overflow, menu)
        return true
    }

    override fun onOptionsItemSelected(item: MenuItem): Boolean {
        when (item.itemId) {
            R.id.action_rescan -> {
                scanOrRequestStorageAccess()
                return true
            }
            R.id.nav_settings -> {
                val navController = findNavController(R.id.nav_host_fragment_content_main)
                navController.navigate(R.id.nav_settings)
                return true
            }
        }
        return super.onOptionsItemSelected(item)
    }

    override fun onSupportNavigateUp(): Boolean {
        val navController = findNavController(R.id.nav_host_fragment_content_main)
        return navController.navigateUp(appBarConfiguration) || super.onSupportNavigateUp()
    }
}
