// Проверка локального макета в невидимом Edge. Работа страницы без доступа к сети.
// Скриншоты нужны только для осмотра и заново создаются при следующем прогоне.
const path = require("node:path");
const assert = require("node:assert/strict");
const {pathToFileURL} = require('node:url');
const {chromium} = require('playwright');
process.chdir(path.resolve(__dirname, '../..'));
(async()=>{
  const browser = await chromium.launch({channel:"msedge",headless:true});
  try {
    // Каждый размер проверяем с чистой страницей, чтобы выбор предыдущего прогона не влиял на результат.
    for (const width of [860,640]){
      const page=await browser.newPage({viewport:{width:width+24,height:1050},locale:'ru-RU',offline:true});
      page.setDefaultTimeout(2500);
      const errors=[];
      page.on("pageerror",e=>errors.push(e.message));
      await page.goto(pathToFileURL(path.resolve("Sirus.html")).href);
      const tab = label=>page.locator("nav").getByRole("button",{name:label,exact:true}).click();
      const local = label=>page.locator(".switches").getByRole("button",{name:label,exact:true}).click();
      const check = async name=> page.locator("main").screenshot({path:"Build/Checks/standard-"+name+"-"+width+".png"});
      assert.equal(await page.locator('nav button').count(),6);
      assert.equal(await page.locator('nav').getByText('Симулятор').count(),0);
      assert.equal(await page.locator("nav").evaluate(el=>el.scrollWidth>el.clientWidth),false);
      assert.equal((await page.locator("main").boundingBox()).width,width);
      await check("overview");
      // Для трёх базовых профессий проверяем переключение и связанные настройки.
      for (const [i,job] of ["Горное дело","Травничество","Рыбалка"].entries()){
        await page.getByRole('button',{name:job,exact:false}).first().click();
        await local("Обзор");
        await page.selectOption("#profile",{index:1});
        assert.ok((await page.innerText('section')).includes(['Титановая жила','Ледошип','Косяк борейского медузника'][i]));
        await page.click("#run");
        assert.equal(await page.innerText("#state"),"На паузе");
        await page.click("#run");
        assert.equal(await page.innerText("#state"),"Работает");
        await page.click("#stop");
        assert.equal(await page.isDisabled("#stop"),true);
        await page.click("#run");
        await local("Настройки");
        await page.locator("input[type=checkbox]").nth(1).check();
        await tab("Ротации");
        assert.equal(await page.isVisible("#professions"),false);
        await tab("Профессии");
        assert.ok(await page.locator("input[type=checkbox]").nth(1).isChecked());
        await local("Журнал");
        assert.ok((await page.innerText("section")).includes("Сеанс остановлен"));
      }
      // Новые занятия доступны независимо от боевых режимов и не переключают профиль рыбалки.
      assert.equal(await page.locator(".modes button").count(),6);
      for (const job of ["Снятие шкур","Портняжное дело","Распыление"]) {
        await page.locator(".modes").getByRole("button",{name:job,exact:false}).click();
        assert.ok((await page.innerText("section")).includes(job));
        if(job==="Снятие шкур"){
          await page.selectOption("section select",{index:1});
          assert.ok((await page.innerText("section")).includes("Охота у ручья"));
        }
        if(job==="Портняжное дело")assert.ok((await page.innerText("section")).includes("Лагерь разбойников"));
        if(job==="Распыление"){
          assert.ok((await page.innerText("section")).includes("Какие вещи распылять"));
          assert.ok(await page.isDisabled("#run"));
          await page.selectOption("section select",{index:1});
        }
        await page.click("#run");
        await page.click("#run");
        assert.equal(await page.innerText("#state"),"На паузе");
        await page.click("#run");
        await page.click("#stop");
        await local("Настройки");
        await local("Журнал");
        assert.ok((await page.innerText("section")).includes("Сеанс остановлен"));
      }
      await page.locator(".modes").getByRole("button",{name:"Рыбалка",exact:false}).click();
      // Снимок места переживает смену примера. Имена выводятся как текст.
      await page.selectOption("#profile",{index:1});
      await page.click("#farmOpen");
      await page.fill("#preset","Берег");
      await page.getByRole("button",{name:"Сохранить как"}).click();
      await page.fill("#changeName","Мост <имя>");
      await page.getByRole("button",{name:"Переименовать"}).click();
      assert.equal(await page.innerText("#presets option"),"Мост <имя>");
      await check("profiles");
      await page.getByRole("button",{name:"К занятию"}).click();
      await page.selectOption("#profile",{index:0});
      await page.click("#farmOpen");
      await page.getByRole("button",{name:"Загрузить"}).click();
      assert.equal(await page.locator("#profile").evaluate(el=>el.selectedIndex),1);
      // Скрыв всё меню, по-прежнему можно вернуть его из заголовка.
      await tab("Ротации");
      assert.equal(await page.getByRole('button',{name:'Проверить',exact:true}).count(),0);
      await page.click("#moduleSettings");
      await check('modules');
      const toggle=key=>page.locator('[data-key="'+key+'"]').click();
      for(const index of [0,1,3,4,5,6])await toggle('page'+index);
      assert.equal(await page.locator('nav button').count(),0);
      await page.getByRole('button',{name:"По умолчанию"}).click();
      await toggle("item0.0");
      await toggle("item3.0");
      await tab("Профессии");
      assert.equal(await page.locator(".modes button").count(),5);
      await tab('PvE');
      assert.ok((await page.innerText('section')).includes("Лесной круг"));
      await page.click("#moduleSettings");
      await page.getByRole('button',{name:"По умолчанию"}).click();
      await toggle("page2");
      assert.equal(await page.locator('nav button').count(),7);
      assert.equal(await page.locator("nav").evaluate(el=>el.scrollWidth>el.clientWidth),false);
      // После восстановления меню обходим все страницы, включая явно включённый симулятор.
      for (const label of ["Ротации","Симулятор","PvE","PvP","Клиент","Справка"]) {
        await tab(label);
        assert.ok((await page.innerText("section")).length>30);
        if(label==="Симулятор"){
          await page.getByRole("button",{name:"Сравнить",exact:true}).click();
          assert.ok((await page.innerText("section")).includes("Версия Б"));
          await check("comparison");
          await page.getByRole("button",{name:"К состоянию",exact:true}).click();
          assert.equal(await page.isVisible('input[type=range]'),true);
        }
        if(label==="PvE"){
          // Оба вида маршрутов должны показывать выбранный путь и отмечать продвижение на шаг.
          for (const [index,title] of [[1,"Лесной круг"],[2,"Путь к хранителю"]]){
            await page.selectOption("#trialMode",{index});
            assert.ok((await page.innerText("section")).includes(title));
            await page.getByRole("button",{name:"Шаг",exact:true}).click();
            assert.ok((await page.innerText("section")).includes("●"));
          }
          await check("route");
        }
        if(label==="PvP"){
          const body=await page.innerText("section");
          assert.ok(body.includes("Выбрали · 2") && body.includes("Урон · нет"));
        }
        if(label==="Клиент"){await local("Персонаж"); await check("character");}
      }
      await tab("Профессии");
      await local("Обзор");
      await check("fishing");
      assert.deepEqual(errors,[]);
      await page.close();
      console.log("HTML "+width+" OK");
    }
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
