namespace BreakReminder
{
    internal static partial class DeferralChallenge
    {
        // Sources checked on 2026-12-21. Questions are paraphrased and deliberately avoid
        // time-sensitive facts such as the current number of moons or active missions.
        // NASA: Jupiter, Mars, Saturn, and Venus facts.
        // https://science.nasa.gov/jupiter/jupiter-facts/
        // https://science.nasa.gov/mars/facts/
        // https://science.nasa.gov/saturn/facts/
        // https://science.nasa.gov/mercury/facts/
        // https://science.nasa.gov/uranus/facts/
        // https://spaceplace.nasa.gov/all-about-venus/en/
        // NASA: Titan, Venus's orbit, and weather on other worlds.
        // https://science.nasa.gov/saturn/moons/titan/facts/
        // https://spaceplace.nasa.gov/years-on-other-planets/sp/
        // https://spaceplace.nasa.gov/weather-on-other-planets/en/
        // NOAA: ocean depth, underwater sound, light in the deep sea, salinity, and vents.
        // https://oceanservice.noaa.gov/facts/oceandepth.html
        // https://oceanservice.noaa.gov/facts/sound.html
        // https://oceanexplorer.noaa.gov/ocean-fact/bioluminescence/
        // https://oceanservice.noaa.gov/facts/whysalty.html
        // https://oceanservice.noaa.gov/facts/vents.html
        // NIST: exact SI definitions of the second and the meter.
        // https://www.nist.gov/pml/special-publication-330/sp-330-section-2
        private static Question[] CreateExtraQuizQuestions()
        {
            return new[]
            {
                new Question("jupiter-great-red-spot", "木星标志性的“大红斑”是什么？", "大型风暴", "火山喷发口", "一片海洋"),
                new Question("io-volcanic-activity", "木卫一最突出的地质特征是什么？", "活跃的火山", "液态甲烷海", "巨大的冰环"),
                new Question("saturn-lower-density-than-water", "太阳系中哪颗行星的平均密度低于水？", "土星", "地球", "火星"),
                new Question("titan-surface-liquid", "土卫六表面的湖海主要由什么液体构成？", "甲烷和乙烷", "液态水和盐", "熔融铁和镍"),
                new Question("titan-atmosphere-nitrogen", "土卫六的大气中最丰富的气体是？", "氮气", "氧气", "二氧化碳"),
                new Question("titan-water-ice-rock", "土卫六上的“岩石”主要是什么物质？", "水冰", "花岗岩", "金属铁"),
                new Question("saturn-ring-material", "土星光环主要由什么组成？", "冰和岩石颗粒", "大片液态水", "连续的气体云"),
                new Question("titan-discovery", "谁最早观测并报告发现了土卫六？", "克里斯蒂安·惠更斯", "伽利略·伽利莱", "艾萨克·牛顿"),
                new Question("venus-greenhouse-atmosphere", "金星表面温度极高，主要原因是什么？", "厚大气层强烈困住热量", "离太阳最近", "持续活跃的火山把大气加热"),
                new Question("venus-orbital-period", "金星绕太阳公转一周大约需要多久？", "225 个地球日", "88 个地球日", "365 个地球日"),
                new Question("mars-olympus-mons", "太阳系中最大的火山奥林帕斯山位于哪里？", "火星", "金星", "木星"),
                new Question("uranus-axial-tilt", "天王星的自转轴与公转轨道面法线的夹角约为多少？", "98 度", "23 度", "180 度"),
                new Question("mariana-challenger-deep", "海底“挑战者深渊”属于哪里？", "马里亚纳海沟", "波多黎各海沟", "汤加海沟"),
                new Question("ocean-sound-speed", "海洋里传播声音的速度大约是多少？", "每秒 1500 米", "每秒 340 米", "每秒 150 米"),
                new Question("ocean-salt-land-source", "海水中的盐，陆地来源主要经由什么带入海洋？", "雨水侵蚀岩石后由河流搬运", "海藻制造后沉入海底", "空气中的氧气直接变成盐"),
                new Question("bioluminescence-chemical-reaction", "深海生物发光，指的是生物通过什么产生光？", "化学反应", "镜面反射阳光", "身体摩擦发热"),
                new Question("deep-ocean-definition", "NOAA 所说的深海通常从多深开始？", "约 200 米", "约 20 米", "约 2000 米"),
                new Question("deep-ocean-no-photosynthesis", "深度超过约 1000 米的海洋通常有什么特点？", "没有阳光，不能进行光合作用", "阳光比海面更强", "水温通常高于 100 摄氏度"),
                new Question("hydrothermal-vent-formation", "海底热液喷口形成时，海水通常会经历什么过程？", "沿海底裂缝渗入并被地热加热", "被月光直接加热成喷泉", "由河水冲刷岩石形成"),
                new Question("hertz-cycle-per-second", "按国际单位制，频率的单位赫兹表示什么？", "每秒一个周期", "每小时一周期", "每米一个周期"),
                new Question("second-cesium-133", "国际单位制中的“秒”用哪种原子的跃迁频率定义？", "铯-133", "氦-4", "氢-1"),
                new Question("speed-of-light-definition", "真空中的光速在 SI 单位中被定为多少？", "299,792,458 米每秒", "1500 米每秒", "9,192,631,770 米每秒"),
                new Question("ganymede-largest-moon", "木星四颗伽利略卫星中，哪颗是太阳系最大的卫星？", "木卫三", "木卫二", "木卫四"),
                new Question("europa-subsurface-ocean", "木卫二表面冰壳之下，科学家认为可能存在什么？", "地下液态水海洋", "森林和河流", "液态甲烷地表湖"),
                new Question("mars-valles-marineris", "位于火星的太阳系最大峡谷系统叫什么？", "水手谷", "科罗拉多大峡谷", "东非大裂谷"),
                new Question("mercury-orbital-period", "水星围绕太阳运行一周大约需要多少地球日？", "88 天", "225 天", "687 天"),
                new Question("venus-hottest-planet", "太阳系中最热的行星是哪一颗？", "金星", "水星", "火星"),
                new Question("astronomical-unit-definition", "天文学家称的“天文单位（AU）”主要表示什么距离？", "地球到太阳的平均距离", "月球到地球的距离", "太阳到木星的距离"),
                new Question("pelagic-bioluminescence", "海洋中的“生物发光”在 200 至 1000 米水层尤其常见于？", "水柱中的动物", "沙滩上的植物", "冰川表面的苔藓"),
                new Question("venus-retrograde-rotation", "金星的自转方向与大多数行星相比如何？", "方向相反", "方向相同且速度最快", "金星完全不自转")
            };
        }
    }
}
