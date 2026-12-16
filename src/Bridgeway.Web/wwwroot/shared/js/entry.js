const target = document.documentElement.dataset.redirect || '/';
location.replace(target + location.search + location.hash);
